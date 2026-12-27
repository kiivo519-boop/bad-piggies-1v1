using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace BadPiggiesVersus
{
    // Active only with the -coop-test-control launch argument: lets a script drive both windows
    // without taking the mouse away from the person using the computer.
    public sealed partial class Match
    {
        private bool testControl;
        private float nextTest, testLag;
        private readonly System.Collections.Generic.Queue<System.Collections.Generic.KeyValuePair<float, string>> delayed = new System.Collections.Generic.Queue<System.Collections.Generic.KeyValuePair<float, string>>();
        private void TickTest()
        {
            if (!testControl || Time.realtimeSinceStartup < nextTest) return;
            nextTest = Time.realtimeSinceStartup + 0.1f;
            string file = Path.Combine(root, "coop-command.txt");
            if (!File.Exists(file)) return;
            string[] lines;
            try { lines = File.ReadAllLines(file); File.Delete(file); } catch (IOException) { return; }
            foreach (string line in lines)
            {
                if (line.Trim() == "") continue;
                Log("TEST " + line);
                try { Run(line.Trim().Split(' ')); } catch (Exception e) { Log("TEST_ERROR " + e); }
            }
        }
        private void Run(string[] a)
        {
            switch (a[0])
            {
                case "HOST": HostGame(); break;
                case "FIND": FindGame(); break;
                case "JOIN": JoinAddress(a[1]); break;
                case "DISCONNECT": Disconnect(); break;
                case "ARENA": OpenArena(a[1]); break;
                case "SHOT": Application.CaptureScreenshot(a[1]); break;
                case "DUMP": Dump(a.Length > 1 ? a[1] : ""); break;
                case "SURVEY": Survey(); break;
                case "SKIP": if (level != null) level.SetGameState(LevelManager.GameState.Building); break;
                case "CLEAR": level.constructionUI.ClearContraption(); break;
                case "PLACE":
                {
                    BasePart.PartType type = (BasePart.PartType)Enum.Parse(typeof(BasePart.PartType), a[1]);
                    ConstructionUI.PartDesc desc = level.constructionUI.FindPartDesc(type);
                    if (desc == null || desc.CurrentCount < 1) throw new InvalidOperationException("No stock " + type);
                    BasePart part = level.constructionUI.SetPartAt(Int32.Parse(a[2]), Int32.Parse(a[3]), desc.part, true);
                    desc.useCount++;
                    if (a.Length > 4) { if (a[4] == "F") part.SetFlipped(true); else part.SetRotation((BasePart.GridRotation)Int32.Parse(a[4])); level.contraptionProto.RefreshConnections(); }
                    break;
                }
                case "VALID": Log("VALID " + level.contraptionProto.ValidateContraption()); break;
                case "PLAY": EventManager.Send(new UIEvent(UIEvent.Type.Play)); break;
                case "UI": EventManager.Send(new UIEvent((UIEvent.Type)Enum.Parse(typeof(UIEvent.Type), a[1]))); break;
                case "GADGET":
                    EventManager.Send(new GadgetControlEvent((BasePart.PartType)Enum.Parse(typeof(BasePart.PartType), a[1]), (BasePart.Direction)Enum.Parse(typeof(BasePart.Direction), a[2])));
                    break;
                case "INFO": Info(); break;
                case "PROBE":
                {
                    StringBuilder s = new StringBuilder("PROBE shader=" + GameManager.Instance.gameData.GetPart(BasePart.PartType.WoodenFrame).renderer.sharedMaterial.shader.name);
                    s.Append(" glyphs="); foreach (char c in "0123456789-+.!?:abcxyzABCXYZ") if (!GameFont().HasCharacter(c)) s.Append(c + " missing ");
                    for (int l = 0; l < 32; l++) if (LayerMask.LayerToName(l) != "")
                    { s.Append("\n  layer " + l + " " + LayerMask.LayerToName(l) + " ignores:"); for (int k = 0; k < 32; k++) if (LayerMask.LayerToName(k) != "" && Physics.GetIgnoreLayerCollision(l, k)) s.Append(" " + LayerMask.LayerToName(k)); }
                    foreach (Collider c in (Collider[])FindObjectsOfType(typeof(Collider))) if (c.gameObject.layer == 2) s.Append("\n  on layer 2: " + c.name + " trigger=" + c.isTrigger);
                    Vector3 p = level.contraptionProto.transform.position;
                    s.Append("\n  ground/ceiling"); for (int x = 0; x <= 330; x += 6)
                    {
                        RaycastHit up; float g = Arena.Ground(p.x + x, p.y + 4); bool roof = Physics.Raycast(new Vector3(p.x + x, (Single.IsNaN(g) ? p.y : g) + 1, 0), Vector3.up, out up, 80, 1 << LayerMask.NameToLayer("Ground"));
                        s.Append(" " + x + ":" + (g - p.y).ToString("0") + "/" + (roof ? up.distance.ToString("0") : "-"));
                    }
                    Log(s.ToString());
                    Transform rocket = GameManager.Instance.gameData.GetPart(BasePart.PartType.CokeBottle).transform; StringBuilder w = new StringBuilder(); Walk(w, rocket, 0, 4);
                    foreach (Sprite q in rocket.GetComponentsInChildren<Sprite>(true)) w.Append("\n sprite " + q.name + " id=" + q.m_id + " local=" + q.transform.localPosition + " rot=" + q.transform.localRotation.eulerAngles);
                    Log(w.ToString()); break;
                }
                case "CLICK":
                {
                    // The same ray and widget events GuiManager uses for a real mouse click.
                    Camera c = HudCamera(); RaycastHit hit;
                    Vector3 at = new Vector3(Single.Parse(a[1]) * Screen.width, Single.Parse(a[2]) * Screen.height, 0);
                    Widget w = Physics.Raycast(c.ScreenPointToRay(at), out hit, 100, 1 << c.gameObject.layer) ? hit.collider.GetComponent<Widget>() : null;
                    Log("CLICK " + (w == null ? "nothing" : w.name));
                    if (w != null) { w.SendInput(new InputEvent(InputEvent.EventType.Press, at)); w.SendInput(new InputEvent(InputEvent.EventType.Release, at)); }
                    break;
                }
                case "SPAWN": spawn = Int32.Parse(a[1]); SaveSettings(); break;
                case "DEBRIS": solidDebris = a[1] == "1"; SaveSettings(); break;
                case "TEAR": // Rip every spring apart the way a hard hit does.
                    foreach (BasePart part in level.contraptionRunning.Parts.ToArray())
                    { Spring s = part as Spring; if (s == null) continue; ConfigurableJoint j = s.GetComponent<ConfigurableJoint>(); if (j == null) continue; Rigidbody o = j.connectedBody; Destroy(j); o.velocity = new Vector3(35, 25, 0); s.OnJointBreak(0); }
                    break;
                case "TYPE": address = a[1]; break;
                case "SCORE": Score[0] = Int32.Parse(a[1]); Score[1] = Int32.Parse(a[2]); break;
                case "LAG": testLag = Single.Parse(a[1]) / 1000; break;
                case "WHERE": Log("WHERE pig=" + level.contraptionRunning.FindPig().transform.position + " tilt=" + level.contraptionRunning.FindPig().rigidbody.velocity + " tntImpulse=" + ModParts.Tnt("impulse") + " tntRadius=" + ModParts.Tnt("radius")); break;
                case "MESSAGE": GameObject.Find(a[1]).SendMessage(a[2]); break;
                default: Log("TEST_UNKNOWN"); break;
            }
        }
        private void Info()
        {
            StringBuilder s = new StringBuilder("INFO phase=" + Phase + " connected=" + Connected + " host=" + IsHost + " level=" + (level != null)
                + (level == null ? "" : " state=" + level.gameState) + " score=" + Score[0] + ":" + Score[1] + " fps=" + (1 / Time.smoothDeltaTime).ToString("0")
                + " states=" + statesReceived + " mean=" + (errorCount == 0 ? 0 : errorSum / errorCount).ToString("0.000") + " max=" + errorMax.ToString("0.00"));
            for (int i = 0; i < parts.Count; i++)
                s.Append("\n  " + i + " side=" + sides[i] + " " + (parts[i] == null ? "GONE" : parts[i].m_partType + " rot=" + parts[i].m_gridRotation + " flip=" + parts[i].m_flipped
                    + " pos=" + parts[i].transform.position.x.ToString("0.00") + "," + parts[i].transform.position.y.ToString("0.00")
                    + " on=" + parts[i].IsEnabled() + " comp=" + parts[i].ConnectedComponent + " effect=" + parts[i].EffectDirection()));
            Log(s.ToString());
        }
        private void Survey()
        {
            LevelManager.CameraLimits c = level.m_cameraLimits;
            Vector3 p = level.contraptionProto.transform.position;
            StringBuilder s = new StringBuilder("SURVEY " + GameManager.Instance.CurrentSceneName + " id=" + ArenaId + " grid=" + level.gridXmin + ".." + level.gridXmax + "x" + level.gridHeight
                + " start=" + p + " limits=" + c.topLeft + c.size + " connected=" + level.RequireConnectedContraption + " sandbox=" + level.m_sandbox + "\n  ground");
            for (int x = -30; x <= 70; x += 2) s.Append(" " + x + ":" + (Arena.Ground(p.x + x, p.y + 30) - p.y).ToString("0.0"));
            s.Append("\n  parts");
            foreach (ConstructionUI.PartDesc d in level.constructionUI.PartDescriptors) s.Append(" " + d.part.m_partType + "=" + d.CurrentCount);
            Log(s.ToString());
        }
        private void Dump(string name)
        {
            StringBuilder s = new StringBuilder("DUMP scene=" + Application.loadedLevelName);
            foreach (SandboxLevels.LevelData d in GameManager.Instance.gameData.m_sandboxLevels.Levels) s.Append(" " + d.m_identifier + "=" + d.m_level.SceneName);
            foreach (GameObject o in (GameObject[])Resources.FindObjectsOfTypeAll(typeof(GameObject)))
                if (name == "" ? o.transform.parent == null && o.activeInHierarchy : o.name == name) Walk(s, o.transform, 0, name == "" ? 3 : 8);
            File.WriteAllText(Path.Combine(root, "CoopLogs/dump-" + (name == "" ? "scene" : name) + ".txt"), s.ToString());
        }
        private static void Walk(StringBuilder s, Transform t, int depth, int max)
        {
            s.Append("\n" + new string(' ', depth * 2) + t.name + " @" + t.position + " scale=" + t.localScale + " active=" + t.gameObject.activeInHierarchy + " layer=" + t.gameObject.layer + " [");
            foreach (Component c in t.GetComponents<Component>()) if (c != null && !(c is Transform)) s.Append(c.GetType().Name + " ");
            s.Append("]");
            TextMesh text = t.GetComponent<TextMesh>();
            if (text != null) s.Append(" text='" + text.text + "' font=" + (text.font == null ? "none" : text.font.name) + " size=" + text.characterSize + "/" + text.fontSize + " anchor=" + text.anchor);
            Button button = t.GetComponent<Button>();
            if (button != null) s.Append(" -> " + (button.MessageTargetObject == null ? "" : button.MessageTargetObject.name) + "." + button.MethodToInvoke + " event=" + button.EventToSend);
            Camera camera = t.GetComponent<Camera>();
            if (camera != null) s.Append(" ortho=" + camera.orthographicSize + " mask=" + camera.cullingMask + " near=" + camera.nearClipPlane + " far=" + camera.farClipPlane + " tag=" + t.tag);
            if (depth < max) foreach (Transform child in t) Walk(s, child, depth + 1, max);
        }
    }
}
