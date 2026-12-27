using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace BadPiggiesVersus
{
    // Finds the opponent without typing an address. Works on a home network and in Radmin VPN,
    // which both deliver broadcasts. Never touches Unity objects.
    public sealed class Lan
    {
        private const int Port = 24681;
        private const string Magic = "BADPIGGIES-1V1|";
        private volatile int job;          // a new job number makes older threads exit
        private volatile string found;

        public void Stop() { job++; found = null; }
        public string Take() { string value = found; found = null; return value; }

        public void Announce(int gamePort)
        {
            Stop(); int mine = job;
            Spawn(delegate
            {
                byte[] data = Encoding.ASCII.GetBytes(Magic + gamePort);
                while (job == mine)
                {
                    foreach (IPAddress local in Locals())
                    {
                        try
                        {
                            using (UdpClient udp = new UdpClient(new IPEndPoint(local, 0)))
                            {
                                udp.EnableBroadcast = true;
                                byte[] b = local.GetAddressBytes();
                                udp.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, Port));
                                // Radmin VPN is one flat 26.0.0.0/8 network.
                                string directed = b[0] == 26 ? "26.255.255.255" : b[0] == 127 ? "127.0.0.1" : b[0] + "." + b[1] + "." + b[2] + ".255";
                                udp.Send(data, data.Length, new IPEndPoint(IPAddress.Parse(directed), Port));
                            }
                        }
                        catch (Exception) { } // An adapter without broadcast must not stop the others.
                    }
                    Thread.Sleep(1000);
                }
            });
        }

        public void Search()
        {
            Stop(); int mine = job;
            Spawn(delegate
            {
                using (Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    socket.Bind(new IPEndPoint(IPAddress.Any, Port));
                    socket.ReceiveTimeout = 500;
                    byte[] buffer = new byte[256];
                    while (job == mine)
                    {
                        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                        int count;
                        try { count = socket.ReceiveFrom(buffer, ref from); }
                        catch (SocketException) { continue; }
                        string text = Encoding.ASCII.GetString(buffer, 0, count);
                        int port;
                        if (!text.StartsWith(Magic) || !Int32.TryParse(text.Substring(Magic.Length), out port) || port < 1024 || port > 65535) continue;
                        if (job == mine) found = ((IPEndPoint)from).Address + "|" + port;
                    }
                }
            });
        }

        private static IPAddress[] Locals()
        {
            System.Collections.Generic.List<IPAddress> list = new System.Collections.Generic.List<IPAddress>();
            list.Add(IPAddress.Loopback);
            try
            {
                foreach (IPAddress a in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                    if (a.AddressFamily == AddressFamily.InterNetwork && !list.Contains(a)) list.Add(a);
            }
            catch (SocketException) { }
            return list.ToArray();
        }

        private static void Spawn(ThreadStart body)
        {
            Thread thread = new Thread(delegate() { try { body(); } catch (Exception) { } });
            thread.IsBackground = true;
            thread.Start();
        }
    }
}
