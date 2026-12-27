using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace BadPiggiesVersus
{
    // This class never calls Unity APIs. One worker owns all sockets.
    public sealed class NetworkSession
    {
        public const int Protocol = 11; // 1v1 wire format; co-op builds used 1-3
        private const int MaxFrame = 16384;
        private readonly string instance;
        private readonly Queue<string> commands = new Queue<string>();
        private readonly Queue<string> events = new Queue<string>();
        private readonly object gate = new object();
        private readonly Thread worker;
        private volatile bool stop;
        private TcpListener listener;
        private TcpClient peer;
        private bool hosting, ready;
        private string remote = "", session = "";
        private readonly byte[] buffer = new byte[MaxFrame + 4];
        private int buffered;
        private DateTime connectedAt, lastReceive, lastPing;
        private readonly Queue<byte[]> outgoing = new Queue<byte[]>();
        private byte[] sending;
        private int sent;
        private DateTime sendStarted;
        private readonly HashSet<string> seen = new HashSet<string>();
        private readonly UTF8Encoding utf8 = new UTF8Encoding(false, true);

        public NetworkSession(string id)
        {
            instance = id;
            worker = new Thread(Run);
            worker.IsBackground = true;
            worker.Start();
        }
        public void Command(string value)
        {
            lock (gate) { if (commands.Count < 256) commands.Enqueue(value); }
        }
        public string NextEvent()
        {
            lock (gate) { return events.Count == 0 ? null : events.Dequeue(); }
        }
        public void Stop() { stop = true; }
        private void Emit(string value)
        {
            lock (gate)
            {
                if (events.Count >= 512) { stop = true; return; }
                events.Enqueue(DateTime.UtcNow.ToString("o") + " " + value);
            }
        }
        private void Run()
        {
            try
            {
                while (!stop)
                {
                    try
                    {
                        for (int i = 0; i < 16; i++)
                        {
                            string command = null;
                            lock (gate) { if (commands.Count > 0) command = commands.Dequeue(); }
                            if (command == null) break;
                            Execute(command);
                        }
                        Accept();
                        for (int i = 0; i < 8 && peer != null; i++) { Pump(); if (sending == null && outgoing.Count == 0) break; }
                    }
                    catch (Exception e)
                    {
                        Emit("ERROR " + e.GetType().Name + " " + e.Message);
                        if (listener != null && !hosting) { listener.Stop(); listener = null; }
                        ClosePeer("error");
                    }
                    Thread.Sleep(4);
                }
            }
            finally { CloseAll("shutdown"); }
        }
        private void Execute(string command)
        {
            string[] args = command.Split(new char[] {'|'}, 3);
            if (args[0] == "DISCONNECT") { CloseAll("local_disconnect"); return; }
            if (args[0] == "TEST_ABORT_SOCKET")
            {
                // Diagnostic abrupt TCP reset, not a graceful Disconnect or a real cable failure.
                if (peer != null) peer.Client.LingerState = new LingerOption(true, 0);
                CloseAll("test_abort_socket");
                return;
            }
            if (args[0] == "BUILD")
            {
                if (!ready) { Emit("NOT_CONNECTED"); return; }
                if (args.Length != 2 || args[1].Length > 16000) throw new IOException("Invalid build envelope");
                Queue("BUILD|" + args[1]);
                return;
            }
            if (args[0] == "V")
            {
                if (!ready) return;
                if (args.Length != 2 || args[1].Length > 16000) throw new IOException("Invalid fight message");
                Queue("V|" + args[1]);
                return;
            }
            if (args[0] == "SEND")
            {
                if (!ready) { Emit("NOT_CONNECTED"); return; }
                string text = args.Length > 1 ? args[1] : "";
                if (text.Length == 0 || text.Length > 256 || utf8.GetByteCount(text) > 512) { Emit("INVALID_TEXT"); return; }
                foreach (char c in text) if (Char.IsControl(c)) { Emit("INVALID_TEXT"); return; }
                string id = Guid.NewGuid().ToString("N");
                Queue("TEST|" + id + "|" + Convert.ToBase64String(utf8.GetBytes(text)));
                Emit("TEST_SENT id=" + id + " peer=" + remote + " text=" + text);
                return;
            }
            if (args[0] != "HOST" && args[0] != "JOIN") { Emit("INVALID_COMMAND"); return; }
            int port;
            IPAddress address;
            if (args.Length != 3 || !Int32.TryParse(args[2], out port) || port < 1024 || port > 65535 || !IPAddress.TryParse(args[1], out address) || address.AddressFamily != AddressFamily.InterNetwork)
            { Emit("INVALID_ADDRESS_OR_PORT"); return; }
            CloseAll("new_session");
            if (args[0] == "HOST")
            {
                listener = new TcpListener(address, port);
                listener.Start(4);
                hosting = true;
                Emit("LISTENING player=1 address=" + address + " port=" + port);
            }
            else
            {
                peer = new TcpClient();
                IAsyncResult pending = peer.BeginConnect(address, port, null, null);
                DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                while (!pending.IsCompleted && !stop && DateTime.UtcNow < deadline) Thread.Sleep(10);
                if (!pending.IsCompleted) throw new IOException("Connect timeout");
                peer.EndConnect(pending);
                SetupPeer();
                Queue("HELLO|" + Protocol + "|" + instance);
                Emit("CONNECTING player=2");
            }
        }
        private void Accept()
        {
            if (listener == null || !listener.Pending()) return;
            TcpClient incoming = listener.AcceptTcpClient();
            if (peer != null)
            {
                // A tiny rejection with a bounded timeout; never on the Unity thread.
                try { incoming.SendTimeout = 100; byte[] data = Frame("REJECT|FULL"); incoming.GetStream().Write(data, 0, data.Length); }
                catch (Exception) { }
                finally { incoming.Close(); }
                Emit("EXTRA_CLIENT_REJECTED reason=FULL");
                return;
            }
            peer = incoming;
            SetupPeer();
            Emit("ACCEPTED awaiting_handshake");
        }
        private void SetupPeer()
        {
            peer.NoDelay = true;
            peer.Client.Blocking = false;
            buffered = 0; ready = false; remote = ""; session = "";
            outgoing.Clear(); sending = null; sent = 0; seen.Clear();
            connectedAt = lastReceive = lastPing = DateTime.UtcNow;
        }
        private byte[] Frame(string body)
        {
            byte[] payload = utf8.GetBytes(body);
            if (payload.Length == 0 || payload.Length > MaxFrame) throw new IOException("Frame too large");
            byte[] frame = new byte[payload.Length + 4];
            frame[0] = (byte)(payload.Length >> 24); frame[1] = (byte)(payload.Length >> 16);
            frame[2] = (byte)(payload.Length >> 8); frame[3] = (byte)payload.Length;
            Array.Copy(payload, 0, frame, 4, payload.Length);
            return frame;
        }
        private void Queue(string body)
        {
            if (outgoing.Count >= 400) throw new IOException("Outgoing queue overflow");
            outgoing.Enqueue(Frame(body));
        }
        private void Pump()
        {
            Socket socket = peer.Client;
            if (socket.Poll(0, SelectMode.SelectRead))
            {
                int count = socket.Receive(buffer, buffered, buffer.Length - buffered, SocketFlags.None);
                if (count == 0) { ClosePeer("remote_closed"); return; }
                buffered += count;
                while (buffered >= 4)
                {
                    int length = (buffer[0] << 24) | (buffer[1] << 16) | (buffer[2] << 8) | buffer[3];
                    if (length < 1 || length > MaxFrame) throw new IOException("Invalid frame length");
                    if (buffered < length + 4) break;
                    string body = utf8.GetString(buffer, 4, length);
                    Array.Copy(buffer, length + 4, buffer, 0, buffered - length - 4);
                    buffered -= length + 4;
                    lastReceive = DateTime.UtcNow;
                    Handle(body);
                    if (peer == null) return;
                }
            }
            if (sending == null && outgoing.Count > 0) { sending = outgoing.Dequeue(); sent = 0; sendStarted = DateTime.UtcNow; }
            if (sending != null && socket.Poll(0, SelectMode.SelectWrite))
            {
                sent += socket.Send(sending, sent, sending.Length - sent, SocketFlags.None);
                if (sent == sending.Length) sending = null;
            }
            DateTime now = DateTime.UtcNow;
            if (sending != null && (now - sendStarted).TotalSeconds > 5) throw new IOException("Send timeout");
            if (!ready && (now - connectedAt).TotalSeconds > 5) throw new IOException("Handshake timeout");
            if ((now - lastReceive).TotalSeconds > 15) throw new IOException("Peer timeout");
            if (ready && (now - lastPing).TotalSeconds > 3) { Queue("PING"); lastPing = now; }
        }
        private static bool IsId(string value)
        {
            if (value.Length != 32) return false;
            foreach (char c in value) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }
        private void Reject(string reason)
        {
            try { peer.Client.Blocking = true; peer.SendTimeout = 100; byte[] data = Frame("REJECT|" + reason); peer.GetStream().Write(data, 0, data.Length); }
            finally { Emit("REJECTED reason=" + reason); ClosePeer(reason); }
        }
        private void Handle(string body)
        {
            string[] p = body.Split('|');
            if (!ready)
            {
                if (hosting && remote != "")
                {
                    if (p.Length != 2 || p[0] != "READY" || p[1] != session) throw new IOException("Invalid READY");
                    ready = true;
                    Emit("HANDSHAKE_OK player=1 peer=" + remote + " session=" + session);
                    return;
                }
                if (!hosting && p.Length == 2 && p[0] == "REJECT" && (p[1] == "FULL" || p[1] == "VERSION")) { Emit("REJECTED reason=" + p[1]); ClosePeer(p[1]); return; }
                if (hosting)
                {
                    if (p.Length != 3 || p[0] != "HELLO" || !IsId(p[2])) throw new IOException("Invalid HELLO");
                    if (p[1] != Protocol.ToString()) { Reject("VERSION"); return; }
                    remote = p[2]; session = Guid.NewGuid().ToString("N");
                    Queue("WELCOME|" + Protocol + "|" + instance + "|" + session + "|2");
                    // Host completes only after the client's READY acknowledgement.
                    ready = false;
                    Emit("WELCOME_SENT peer=" + remote + " session=" + session);
                    return;
                }
                if (p.Length != 5 || p[0] != "WELCOME" || p[1] != Protocol.ToString() || !IsId(p[2]) || !IsId(p[3]) || p[4] != "2") throw new IOException("Invalid WELCOME");
                remote = p[2]; session = p[3]; ready = true;
                Queue("READY|" + session);
                Emit("HANDSHAKE_OK player=2 peer=" + remote + " session=" + session);
                return;
            }
            if (p.Length == 1 && p[0] == "PING") { Queue("PONG"); return; }
            if (p.Length == 1 && p[0] == "PONG") return;
            if (p.Length == 2 && p[0] == "V") { Emit("V_FROM " + p[1]); return; }
            if (p.Length == 2 && p[0] == "BUILD")
            {
                byte[] data = Convert.FromBase64String(p[1]);
                if (data.Length < 1 || data.Length > 12000) throw new IOException("Invalid build length");
                string value = utf8.GetString(data);
                foreach (char c in value) if (c < 32 || c > 126) throw new IOException("Invalid build character");
                Emit("BUILD_FROM " + remote + " " + p[1]);
                return;
            }
            if (p.Length == 3 && p[0] == "TEST" && IsId(p[1]))
            {
                byte[] data = Convert.FromBase64String(p[2]);
                if (data.Length == 0 || data.Length > 512) throw new IOException("Invalid text length");
                string text = utf8.GetString(data);
                if (text.Length > 256) throw new IOException("Invalid text length");
                foreach (char c in text) if (Char.IsControl(c)) throw new IOException("Control character in text");
                if (seen.Count >= 4096) throw new IOException("Session message limit");
                if (seen.Add(p[1])) Emit("TEST_RECEIVED id=" + p[1] + " peer=" + remote + " text=" + text);
                Queue("ACK|" + p[1]); return;
            }
            if (p.Length == 2 && p[0] == "ACK" && IsId(p[1])) { Emit("ACK_RECEIVED id=" + p[1]); return; }
            throw new IOException("Unexpected message type or fields");
        }
        private void ClosePeer(string reason)
        {
            if (peer != null) { peer.Close(); peer = null; Emit("DISCONNECTED reason=" + reason); }
            ready = false; buffered = 0; outgoing.Clear(); sending = null;
            if (listener != null) Emit("LISTENING player=1");
        }
        private void CloseAll(string reason)
        {
            if (listener != null) { listener.Stop(); listener = null; }
            ClosePeer(reason); hosting = false;
            Emit("IDLE reason=" + reason);
        }
    }
}