using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using UnityEngine;

namespace BadPiggiesVersus
{
    // All interface is made from the game's own buttons, sounds and font.
    public sealed partial class Match
    {
        private const string DefaultArena = "S-F";
        // Where the two vehicles stand, measured from the sandbox's own starting place.
        private static readonly string[] SpawnNames = { "NEAR", "MIDDLE", "FAR", "HILL" };
        private static readonly float[] SpawnLeft = { 38, 36, 36, 78 }, SpawnRight = { 64, 88, 114, 186 };
        private int spawn = 1; private bool solidDebris;

        private sealed class Label
        {
            public GameObject Root; public TextMesh Front, Back;
            public void Set(string text) { if (Front.text != text) { Front.text = text; Back.text = text; } }
        }
        private Font font;
        private Label banner, status, score, scoreYou, scoreRival, debrisLabel, spawnLabel, menuHint, menuAddress, typedAddress;
        private float bannerUntil; private string bannerText = "";
        private GameObject menuButton, page, menuNode;
        private bool pageOpen, tidied;
        private string address = "";

        private void HudReset()
        {
            settingsMenu = null; typedAddress = null; banner = status = score = scoreYou = scoreRival = debrisLabel = spawnLabel = menuHint = menuAddress = null;
            menuButton = page = menuNode = null; pageOpen = tidied = false;
        }
        private void Announce(string text, float seconds) { bannerText = text; bannerUntil = Time.realtimeSinceStartup + seconds; Log("ANNOUNCE " + text); }

        // The PC game ships this font without Cyrillic letters, hence the English captions.
        private Font GameFont()
        {
            if (font == null) font = (Font)Resources.Load("Localization/Fonts/CCBattleCryRegular", typeof(Font));
            if (font == null) font = Localizer.Instance.EnglishFont;
            return font;
        }
        // That font has no 4, 7, 8 or 9. The one on the part counters has all digits.
        private Font digits;
        private Font DigitFont()
        {
            if (digits != null) return digits;
            foreach (Font f in (Font[])Resources.FindObjectsOfTypeAll(typeof(Font)))
            {
                bool all = true; foreach (char c in "0123456789.") all &= f.HasCharacter(c);
                if (all && (digits == null || f.name.StartsWith("CCBattleCry"))) digits = f;
            }
            Log("DIGITS " + (digits == null ? "none" : digits.name));
            return digits == null ? GameFont() : digits;
        }
        private static void UseFont(Label label, Font f)
        {
            foreach (TextMesh t in new TextMesh[] { label.Front, label.Back })
            { Color c = t.renderer.material.color; t.font = f; t.renderer.material = f.material; t.renderer.material.color = c; }
        }
        private static Camera HudCamera()
        { GameObject o = GameObject.FindWithTag("HUDCamera"); return o == null ? null : o.camera; }

        private Label Text(Transform parent, Vector3 position, float size, Color color)
        {
            Label label = new Label();
            label.Root = new GameObject("VersusText"); label.Root.layer = HudCamera().gameObject.layer;
            label.Back = Mesh(label.Root.transform, new Vector3(size * 0.6f, -size * 0.6f, 0.05f), size, Color.black);
            label.Front = Mesh(label.Root.transform, Vector3.zero, size, color);
            label.Root.transform.position = position;
            if (parent != null) label.Root.transform.parent = parent;
            return label;
        }
        private TextMesh Mesh(Transform parent, Vector3 offset, float size, Color color)
        {
            GameObject o = new GameObject("Text"); o.layer = parent.gameObject.layer;
            o.transform.parent = parent; o.transform.localPosition = offset;
            o.AddComponent<MeshRenderer>();
            TextMesh text = o.AddComponent<TextMesh>();
            text.font = GameFont(); text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
            text.characterSize = size;
            o.renderer.material = GameFont().material; o.renderer.material.color = color;
            return text;
        }
        private Vector3 HudPoint(float x, float y, float depth)
        { Camera c = HudCamera(); Vector3 p = c.ViewportToWorldPoint(new Vector3(x, y, 1)); p.z = c.transform.position.z + depth; return p; }

        private void TickHud()
        {
            if (HudCamera() == null) return;
            if (Application.loadedLevelName == "MainMenu") { TickMenu(); return; }
            if (!InArena || level == null) return;
            if (banner == null)
            {
                banner = Text(null, HudPoint(0.5f, 0.66f, 1.5f), TextSize * 2.4f, Color.white);
                status = Text(null, HudPoint(0.5f, 0.895f, 1.5f), TextSize * 0.8f, Color.white);
                Color gold = new Color(1, 0.87f, 0.2f);
                score = Text(null, HudPoint(0.5f, 0.955f, 1.5f), TextSize * 1.2f, gold); UseFont(score, DigitFont());
                scoreYou = Text(null, HudPoint(0.5f, 0.955f, 1.5f) + Vector3.left * 3.4f, TextSize * 1.2f, gold);
                scoreRival = Text(null, HudPoint(0.5f, 0.955f, 1.5f) + Vector3.right * 3.8f, TextSize * 1.2f, gold);
            }
            if (!buttonsReady) buttonsReady = ModParts.AddButtons(); else ModParts.TickButtons();
            if (!zoomed) zoomed = FitGrid();
            banner.Set(Time.realtimeSinceStartup < bannerUntil ? bannerText : "");
            score.Set(Connected ? Score[LocalSide] + " - " + Score[1 - LocalSide] : ""); scoreYou.Set(Connected ? "you" : ""); scoreRival.Set(Connected ? "rival" : "");
            LevelManager.GameState state = level.gameState;
            status.Set(state != LevelManager.GameState.Building ? "" : !Connected ? (Waiting ? "Waiting for rival..." : "Practice")
                : mine != null ? "Ready! Waiting for rival..." : theirs != null ? "Rival is ready! Press OK" : "Build a machine and press OK");
            // The arrows that move a machine on the grid sit in the middle while building.
            float x = state == LevelManager.GameState.Building ? 0.235f : 0.5f;
            Vector3 top = HudPoint(x, 0.955f, 1.5f);
            score.Root.transform.position = top; scoreYou.Root.transform.position = top + Vector3.left * 3; scoreRival.Root.transform.position = top + Vector3.right * 3.1f;
            status.Root.transform.position = HudPoint(x, 0.895f, 1.5f);
            Tidy(state);
            TickSettings();
        }
        private bool buttonsReady, zoomed;
        // The bigger grid needs a slightly wider look while building.
        private static bool FitGrid()
        {
            IngameCamera eye = WPFMonoBehaviour.ingameCamera;
            if (eye == null) return false;
            FieldInfo zoom = typeof(IngameCamera).GetField("m_cameraBuildZoom", BindingFlags.Instance | BindingFlags.NonPublic);
            CameraPreview path = eye.GetComponent<CameraPreview>();
            float old = (float)zoom.GetValue(eye);
            if (path == null || path.m_controlPoints.Count == 0 || old <= 0) return false;
            float grown = old * 1.3f;
            zoom.SetValue(eye, grown);
            path.m_controlPoints[path.m_controlPoints.Count - 1].position += new Vector2(0.5f, 0.1f);
            path.m_controlPoints[path.m_controlPoints.Count - 1].zoom = grown;
            return true;
        }
        // A paused or star-collecting screen makes no sense in a live fight.
        private void Tidy(LevelManager.GameState state)
        {
            if (Phase == Phase.Building) { tidied = false; return; }
            if (tidied || state != LevelManager.GameState.Running) return;
            GameObject gui = GameObject.Find("InGameGUI");
            Transform flight = gui == null ? null : gui.transform.FindChild("InGameFlightMenu");
            if (flight == null) return;
            tidied = true;
            foreach (Transform child in flight)
            {
                Button b = child.GetComponent<Button>();
                if ((b != null && b.EventToSend == UIEvent.Type.Pause) || child.GetComponentInChildren<StarsCounter>() != null) child.gameObject.SetActive(false);
            }
        }

        // ---- Fight settings on the building screen -------------------------------------------
        private GameObject settingsMenu;
        private void TickSettings()
        {
            if (settingsMenu == null)
            {
                GameObject gui = GameObject.Find("InGameGUI");
                Transform build = gui == null ? null : gui.transform.FindChild("InGameBuildMenu");
                if (build == null || !build.gameObject.activeInHierarchy) return;
                Button source = null;
                foreach (Button b in build.GetComponentsInChildren<Button>()) if (b.EventToSend == UIEvent.Type.Pause) source = b;
                if (source == null) return;
                settingsMenu = new GameObject("VersusSettings"); settingsMenu.transform.parent = build;
                debrisLabel = SettingButton(source, 0.74f, "ToggleDebris"); spawnLabel = SettingButton(source, 0.57f, "NextSpawn");
            }
            debrisLabel.Set("debris\n" + (solidDebris ? "ON" : "OFF")); spawnLabel.Set("spawn\n" + SpawnNames[spawn]);
        }
        private Label SettingButton(Button source, float y, string method)
        {
            GameObject copy = (GameObject)Instantiate(source.gameObject);
            Vector3 at = HudPoint(0, y, 1.9f); at.x += 1.75f; at.z = source.transform.position.z;
            Bind(copy, "Versus" + method, at, 0.85f, method, settingsMenu.transform);
            ModParts.Dress(copy.GetComponent<Sprite>(), "disc", 3, 3);
            return Text(copy.transform, at + new Vector3(0, 0, -0.5f), TextSize * 0.62f, Color.white);
        }
        public void ToggleDebris() { if (!MayChange()) return; solidDebris = !solidDebris; SaveSettings(); }
        public void NextSpawn() { if (!MayChange()) return; spawn = (spawn + 1) % SpawnNames.Length; SaveSettings(); }
        private bool MayChange()
        {
            if (IsAuthority) return true;
            Announce("Host picks this", 1.5f); return false;
        }
        private void SaveSettings()
        { PlayerPrefs.SetInt("VersusDebris", solidDebris ? 1 : 0); PlayerPrefs.SetInt("VersusSpawn", spawn); PlayerPrefs.Save(); SendSettings(); }
        private void LoadSettings()
        { solidDebris = PlayerPrefs.GetInt("VersusDebris", 0) == 1; spawn = Mathf.Clamp(PlayerPrefs.GetInt("VersusSpawn", 1), 0, SpawnNames.Length - 1); }
        private void SendSettings()
        { if (IsHost) Send(Msg.Settings, delegate(System.IO.BinaryWriter w) { w.Write(solidDebris); w.Write((byte)spawn); }); }

        // ---- Main menu -----------------------------------------------------------------------
        private const float TextSize = 0.1f;
        private void TickMenu()
        {
            if (menuButton == null)
            {
                menuNode = GameObject.Find("MainMenuPage");
                if (menuNode == null) return;
                menuButton = RoundButton("VersusButton", new Vector3(8.2f, -0.5f, -11), 1.3f, "1 VS 1", "OpenVersusPage", menuNode.transform);
            }
            if (!pageOpen) return;
            if (page == null) BuildPage();
            foreach (char c in Input.inputString)
            {
                if (c == '\b') { if (address.Length > 0) address = address.Substring(0, address.Length - 1); }
                else if (c == '\n' || c == '\r') { IPAddress ip; if (address.Split('.').Length == 4 && IPAddress.TryParse(address, out ip)) JoinAddress(address); else Problem = "Address looks like 26.1.2.3"; }
                else if ((Char.IsDigit(c) || c == '.') && address.Length < 15) { address += c; Problem = ""; }
            }
            if (Input.GetKeyDown(KeyCode.Escape)) { CloseVersusPage(); return; }
            menuHint.Set(Problem != "" ? Problem : address != "" && !Waiting && !Searching ? "Press Enter to connect" : Searching ? "Looking for a friend's fight..." : Waiting && IsHost ? "Waiting... now your friend presses FIND" : Waiting ? "Connecting..." : "One player hosts, the other one finds");
            menuAddress.Set(address == "" ? "Not found? Type the address here" : ""); typedAddress.Set(address);
        }
        private void BuildPage()
        {
            page = new GameObject("VersusPage"); page.transform.position = Vector3.zero;
            RoundButton("VersusHost", new Vector3(-4.5f, 1, -11), 1.7f, "HOST", "HostGame", page.transform);
            RoundButton("VersusFind", new Vector3(4.5f, 1, -11), 1.7f, "FIND", "FindGame", page.transform);
            GameObject close = (GameObject)Instantiate(menuNode.transform.FindChild("QuitButton").gameObject);
            Bind(close, "VersusClose", new Vector3(0, -8, -11), 1.2f, "CloseVersusPage", page.transform);
            Text(page.transform, new Vector3(0, 7, -12), TextSize * 2.2f, Color.white).Set("1 VS 1");
            menuHint = Text(page.transform, new Vector3(0, -3.2f, -12), TextSize, Color.white);
            menuAddress = Text(page.transform, new Vector3(0, -5.2f, -12), TextSize * 0.8f, new Color(1, 0.87f, 0.2f));
            typedAddress = Text(page.transform, new Vector3(0, -5.2f, -12), TextSize, new Color(1, 0.87f, 0.2f)); UseFont(typedAddress, DigitFont());
        }
        private GameObject RoundButton(string name, Vector3 position, float scale, string caption, string method, Transform parent)
        {
            // The gear button without its gear is the game's plain green button.
            GameObject copy = (GameObject)Instantiate(menuNode.transform.FindChild("OptionsButton/GearButton").gameObject);
            foreach (Transform child in copy.transform) Destroy(child.gameObject);
            Destroy(copy.animation);
            Bind(copy, name, position, scale, method, parent);
            Text(copy.transform, position + new Vector3(0, 0, -0.5f), TextSize * (1.3f), Color.white).Set(caption);
            return copy;
        }
        private static readonly FieldInfo OriginalScale = typeof(Button).GetField("originalScale", BindingFlags.Instance | BindingFlags.NonPublic);
        private void Bind(GameObject copy, string name, Vector3 position, float scale, string method, Transform parent)
        {
            copy.name = name;
            foreach (ScreenPlacement placement in copy.GetComponents<ScreenPlacement>()) { placement.enabled = false; Destroy(placement); }
            copy.transform.parent = parent; copy.transform.position = position; copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one * scale;
            Button b = copy.GetComponent<Button>();
            OriginalScale.SetValue(b, copy.transform.localScale);
            b.EventToSend = UIEvent.Type.None;
            b.MessageTargetObject = gameObject; b.TargetComponent = "Match"; b.MessageParameter = ""; b.MethodToInvoke = method;
        }
        public void OpenVersusPage()
        { pageOpen = true; Problem = ""; menuNode.transform.position += Vector3.up * 100; if (page != null) page.SetActive(true); }
        public void CloseVersusPage()
        { pageOpen = false; Disconnect(); if (page != null) page.SetActive(false); menuNode.transform.position -= Vector3.up * 100; }
    }
}
