using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using UndertaleModLib.Models;

EnsureDataLoaded();

if (Data.GeneralInfo.Name.Content != "NXTALE" && !Data.GeneralInfo.Name.Content.StartsWith("UNDERTALE")) 
{
    ScriptMessage("警告: このスクリプトはUNDERTALE専用に調整されています。");
}

int seedValue = 0;
float powerValue = 0.6f;
string logSavedPath = ""; 

// --- オプション用のデータクラス ---
public class CorruptOption
{
    public string OriginalText;
    public string TagName;
    public float Power = -1f; // -1 の場合は「全体Power(Default)」を使用する
}

// --- オプションフラグ群 & 個別Power値 ---
bool optShuffleSprites = false; float powShuffleSprites = 0f;
bool optProtectFrisk = false; 
bool optShuffleBackgrounds = false; float powShuffleBackgrounds = 0f;
bool optShuffleBGM = false; float powShuffleBGM = 0f;
bool optShuffleSE = false; float powShuffleSE = 0f;
bool optShuffleAudioMixed = false; float powShuffleAudioMixed = 0f;
bool optShuffleDialogs = false; float powShuffleDialogs = 0f;
bool optShuffleFonts = false; float powShuffleFonts = 0f;
bool optShuffleEvents = false; float powShuffleEvents = 0f;
bool optCorruptObjSprite = false; float powCorruptObjSprite = 0f;
bool optCorruptObjScale = false; float powCorruptObjScale = 0f;
bool optCorruptRoomBG = false; float powCorruptRoomBG = 0f;
bool optShufflePaths = false; float powShufflePaths = 0f;

// --- グローバル保護（ブラックリスト）関数 ---
bool IsProtected(string name)
{
    if (string.IsNullOrEmpty(name)) return true;
    name = name.ToLower();
    
    if (name.StartsWith("obj_base_writer") || name.StartsWith("obj_writer") || name.Contains("writer") || 
        name.StartsWith("obj_dialoguer") || name.StartsWith("obj_choicer") || name.StartsWith("obj_face") || 
        name.Contains("controller") || name.Contains("encounter") || name.Contains("fader") || 
        name.Contains("mainchara") || name.Contains("solid") || name.Contains("door") || 
        name.Contains("save") || name.Contains("system") || name.Contains("time") || 
        name.Contains("intro") || name.Contains("title") || name.Contains("menu") || 
        name.Contains("border") || name.Contains("battle") || name.Contains("shadow") || 
        name.Contains("gaster") || name.Contains("error") || name.Contains("music") || 
        name.Contains("heart") || name.Contains("parent") || name.Contains("attack") ||
        name.Contains("trigger") || name.Contains("cutscene") || name.Contains("marker") || name.Contains("event"))
    {
        return true;
    }
    return false;
}

// --- GUIの構築 ---
using (Form form = new Form())
{
    form.Text = "Custom Corruptor (Advanced Options)";
    form.Size = new Size(550, 700); // UI拡張のため高さを少し拡大
    form.MinimumSize = new Size(480, 650);
    form.StartPosition = FormStartPosition.CenterScreen;

    Label lblInfo = new Label() 
    { 
        Text = "破壊する項目とPowerを指定してください。\n各項目をクリックすると、個別にPowerを微調整できます。", 
        Location = new Point(15, 10), AutoSize = true, Font = new Font("Meiryo", 9, FontStyle.Bold) 
    };
    
    Label lblSeed = new Label() { Text = "Seed:", Location = new Point(15, 52), AutoSize = true, Font = new Font("Meiryo", 9) };
    TextBox txtSeed = new TextBox() { Text = "0", Location = new Point(55, 49), Width = 80 };
    
    Button btnRandomSeed = new Button() { Text = "乱数", Location = new Point(140, 48), Width = 45, Height = 23, Font = new Font("Meiryo", 8) };
    btnRandomSeed.Click += (s, e) => { txtSeed.Text = new Random().Next(1, 99999999).ToString(); };

    Label lblPower = new Label() { Text = "全体(Base) Power:", Location = new Point(195, 52), AutoSize = true, Font = new Font("Meiryo", 9) };
    TextBox txtPower = new TextBox() { Text = "0.6", Location = new Point(315, 49), Width = 50 };

    TreeView tv = new TreeView();
    tv.Location = new Point(15, 85);
    tv.Size = new Size(500, 470);
    tv.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
    tv.CheckBoxes = true;
    tv.Font = new Font("Meiryo", 9);
    tv.HideSelection = false;

    // --- 個別Power設定用のUI ---
    Label lblItemPower = new Label() { Text = "項目を選択してください (個別設定可能)", Location = new Point(15, 565), AutoSize = true, Font = new Font("Meiryo", 9) };
    lblItemPower.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
    TextBox txtItemPower = new TextBox() { Location = new Point(15, 585), Width = 50, Enabled = false };
    txtItemPower.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
    Button btnSetItemPower = new Button() { Text = "適用", Location = new Point(75, 583), Width = 50, Height = 25, Enabled = false };
    btnSetItemPower.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
    Button btnResetItemPower = new Button() { Text = "デフォルトに戻す", Location = new Point(135, 583), Width = 110, Height = 25, Enabled = false };
    btnResetItemPower.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;

    void UpdateNodeText(TreeNode node)
    {
        if (node.Tag is CorruptOption opt && opt.TagName != "ProtectFrisk")
        {
            if (opt.Power < 0)
                node.Text = opt.OriginalText + " [Default]";
            else
                node.Text = opt.OriginalText + $" [Power: {opt.Power:F2}]";
        }
    }

    tv.AfterSelect += (s, e) =>
    {
        if (e.Node.Tag is CorruptOption opt && opt.TagName != "ProtectFrisk")
        {
            lblItemPower.Text = $"選択中: {opt.OriginalText}";
            txtItemPower.Enabled = true;
            btnSetItemPower.Enabled = true;
            btnResetItemPower.Enabled = true;
            txtItemPower.Text = opt.Power < 0 ? "" : opt.Power.ToString("F2");
        }
        else
        {
            lblItemPower.Text = "項目を選択してください (個別設定可能)";
            txtItemPower.Enabled = false;
            btnSetItemPower.Enabled = false;
            btnResetItemPower.Enabled = false;
            txtItemPower.Text = "";
        }
    };

    btnSetItemPower.Click += (s, e) =>
    {
        if (tv.SelectedNode?.Tag is CorruptOption opt)
        {
            if (float.TryParse(txtItemPower.Text, out float p))
            {
                if (p < 0f) p = 0f;
                if (p > 1f) p = 1f;
                opt.Power = p;
                txtItemPower.Text = p.ToString("F2");
                UpdateNodeText(tv.SelectedNode);
            }
        }
    };

    btnResetItemPower.Click += (s, e) =>
    {
        if (tv.SelectedNode?.Tag is CorruptOption opt)
        {
            opt.Power = -1f;
            txtItemPower.Text = "";
            UpdateNodeText(tv.SelectedNode);
        }
    };

    tv.AfterCheck += (s, e) =>
    {
        if (e.Action != TreeViewAction.Unknown)
        {
            void CheckAllChildren(TreeNode node, bool isChecked)
            {
                foreach (TreeNode child in node.Nodes)
                {
                    child.Checked = isChecked;
                    CheckAllChildren(child, isChecked);
                }
            }
            CheckAllChildren(e.Node, e.Node.Checked);
        }
    };

    TreeNode AddOption(TreeNode parent, string text, string tag)
    {
        TreeNode node = parent.Nodes.Add(text);
        node.Tag = new CorruptOption { OriginalText = text, TagName = tag };
        UpdateNodeText(node);
        return node;
    }

    TreeNode gfxNode = tv.Nodes.Add("【グラフィック崩壊】");
    TreeNode sprNode = AddOption(gfxNode, "スプライト(画像)をシャッフル", "ShuffleSprites");
    AddOption(sprNode, "┗ フリスク(主人公)の見た目を保護", "ProtectFrisk");
    AddOption(gfxNode, "背景画像とマップチップをシャッフル", "ShuffleBackgrounds");

    TreeNode audioNode = tv.Nodes.Add("【オーディオ崩壊】");
    AddOption(audioNode, "BGMを個別にシャッフル", "ShuffleBGM");
    AddOption(audioNode, "効果音(SE)を個別にシャッフル", "ShuffleSE");
    AddOption(audioNode, "★ BGMとSEをすべて混ぜてカオスにシャッフル", "ShuffleAudioMixed");

    TreeNode textNode = tv.Nodes.Add("【テキスト崩壊】");
    AddOption(textNode, "テキスト(セリフ)をシャッフル", "ShuffleDialogs");
    AddOption(textNode, "フォントをシャッフル", "ShuffleFonts");

    TreeNode eventNode = tv.Nodes.Add("【イベント・挙動崩壊】");
    AddOption(eventNode, "会話・調査イベントをシャッフル", "ShuffleEvents");
    AddOption(eventNode, "パス(移動軌道)をシャッフル", "ShufflePaths");

    TreeNode roomNode = tv.Nodes.Add("【ルーム・空間崩壊】");
    AddOption(roomNode, "マップ配置物の見た目(スプライト)を無作為化", "CorruptObjSprite");
    AddOption(roomNode, "マップ配置物のサイズ(スケール)を崩壊", "CorruptObjScale");
    AddOption(roomNode, "ルームの背景設定を書き換え", "CorruptRoomBG");

    void SetChecked(TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes)
        {
            node.Checked = true;
            SetChecked(node.Nodes);
        }
    }
    SetChecked(tv.Nodes);
    tv.ExpandAll();

    Button btnApply = new Button() 
    { 
        Text = "Corrupt !!", 
        Size = new Size(180, 40), 
        Font = new Font(form.Font, FontStyle.Bold), 
        BackColor = Color.LightCoral 
    };
    btnApply.Location = new Point((form.ClientSize.Width - btnApply.Width) / 2, form.ClientSize.Height - btnApply.Height - 15);
    btnApply.Anchor = AnchorStyles.Bottom;

    Dictionary<string, float> finalTargetPowers = new Dictionary<string, float>();

    btnApply.Click += (s, e) =>
    {
        finalTargetPowers.Clear();
        float.TryParse(txtPower.Text, out powerValue);
        if (powerValue < 0) powerValue = 0;
        if (powerValue > 1) powerValue = 1;

        void Collect(TreeNodeCollection nodes)
        {
            foreach (TreeNode node in nodes)
            {
                if (node.Checked && node.Tag is CorruptOption opt)
                {
                    if (opt.TagName == "ProtectFrisk")
                    {
                        finalTargetPowers[opt.TagName] = 1.0f; // フラグ用
                    }
                    else
                    {
                        float p = opt.Power < 0 ? powerValue : opt.Power;
                        finalTargetPowers[opt.TagName] = p;
                    }
                }
                Collect(node.Nodes);
            }
        }
        Collect(tv.Nodes);
        
        form.DialogResult = DialogResult.OK;
        form.Close();
    };

    form.Controls.AddRange(new Control[] { lblInfo, lblSeed, txtSeed, btnRandomSeed, lblPower, txtPower, tv, lblItemPower, txtItemPower, btnSetItemPower, btnResetItemPower, btnApply });

    if (form.ShowDialog() == DialogResult.OK)
    {
        int.TryParse(txtSeed.Text, out seedValue);

        // 各フラグと適用Powerのパース
        void ApplyOpt(string tag, out bool optFlag, out float powVal)
        {
            if (finalTargetPowers.ContainsKey(tag))
            {
                optFlag = true;
                powVal = finalTargetPowers[tag];
            }
            else
            {
                optFlag = false;
                powVal = 0f;
            }
        }

        ApplyOpt("ShuffleSprites", out optShuffleSprites, out powShuffleSprites);
        optProtectFrisk = finalTargetPowers.ContainsKey("ProtectFrisk");
        ApplyOpt("ShuffleBackgrounds", out optShuffleBackgrounds, out powShuffleBackgrounds);
        ApplyOpt("ShuffleBGM", out optShuffleBGM, out powShuffleBGM);
        ApplyOpt("ShuffleSE", out optShuffleSE, out powShuffleSE);
        ApplyOpt("ShuffleAudioMixed", out optShuffleAudioMixed, out powShuffleAudioMixed);
        ApplyOpt("ShuffleDialogs", out optShuffleDialogs, out powShuffleDialogs);
        ApplyOpt("ShuffleFonts", out optShuffleFonts, out powShuffleFonts);
        ApplyOpt("ShuffleEvents", out optShuffleEvents, out powShuffleEvents);
        ApplyOpt("ShufflePaths", out optShufflePaths, out powShufflePaths);
        ApplyOpt("CorruptObjSprite", out optCorruptObjSprite, out powCorruptObjSprite);
        ApplyOpt("CorruptObjScale", out optCorruptObjScale, out powCorruptObjScale);
        ApplyOpt("CorruptRoomBG", out optCorruptRoomBG, out powCorruptRoomBG);

        // ログ保存（個別設定した項目も一緒に保存する）
        try
        {
            string logDir;
            if (!string.IsNullOrEmpty(ScriptPath))
                logDir = Path.GetDirectoryName(ScriptPath);
            else
                logDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

            logSavedPath = Path.Combine(logDir, "seedHistory.log");

            string customLog = "";
            foreach (var kvp in finalTargetPowers)
            {
                if (kvp.Key != "ProtectFrisk" && kvp.Value != powerValue)
                    customLog += $" [{kvp.Key}:{kvp.Value:F2}]";
            }

            string logLine = $"[{DateTime.Now:yyyy/MM/dd HH:mm:ss}] Seed: {seedValue}, BasePower: {powerValue:F2}{customLog}\r\n";
            File.AppendAllText(logSavedPath, logLine);
        }
        catch (Exception ex)
        {
            ScriptMessage("履歴の保存に失敗しました: " + ex.Message);
        }
    }
    else
    {
        ScriptMessage("キャンセルされました。");
        return;
    }
}

// ====================== コラプト処理 ======================
Random rng = new Random(seedValue);

static void ShuffleOnlySelected<T>(IList<T> list, IList<int> selected, Action<int, int> swapFunc, Random rnd)
{
    int n = selected.Count;
    while (n > 1)
    {
        n--;
        int k = rnd.Next(n + 1);
        swapFunc(selected[n], selected[k]);
        int idx = selected[k];
        selected[k] = selected[n];
        selected[n] = idx;
    }
}

static void SelectSome(IList<int> list, float amountToKeep, Random rnd)
{
    int toRemove = (int)(list.Count * (1 - amountToKeep));
    for (int i = 0; i < toRemove; i++) list.RemoveAt(rnd.Next(list.Count));
}

// -------------------------------------------------------------
if (optShuffleSprites)
{
    Dictionary<UndertaleSprite, UndertaleSprite> sprMap = new Dictionary<UndertaleSprite, UndertaleSprite>();
    var originalSprites = Data.Sprites.ToList();
    List<int> allSprites = new List<int>();

    for (int i = 0; i < Data.Sprites.Count; i++)
    {
        if (optProtectFrisk && Data.Sprites[i].Name.Content.StartsWith("spr_mainchara")) continue;
        allSprites.Add(i);
    }
    SelectSome(allSprites, powShuffleSprites, rng);
    ShuffleOnlySelected(allSprites, allSprites, (n, k) => { var v = Data.Sprites[k]; Data.Sprites[k] = Data.Sprites[n]; Data.Sprites[n] = v; }, rng);

    for (int i = 0; i < originalSprites.Count; i++) sprMap[originalSprites[i]] = Data.Sprites[i];

    foreach (var obj in Data.GameObjects)
    {
        if (obj == null) continue;
        if (obj.Sprite != null && sprMap.TryGetValue(obj.Sprite, out var newSpr))
            obj.Sprite = newSpr;
        if (obj.TextureMaskId != null && sprMap.TryGetValue(obj.TextureMaskId, out var newMask))
            obj.TextureMaskId = newMask;
    }
}

if (optShuffleBackgrounds)
{
    Dictionary<UndertaleBackground, UndertaleBackground> bgMap = new Dictionary<UndertaleBackground, UndertaleBackground>();
    var originalBackgrounds = Data.Backgrounds.ToList();
    List<int> allBackgrounds = new List<int>();

    for (int i = 0; i < Data.Backgrounds.Count; i++) allBackgrounds.Add(i);
    
    SelectSome(allBackgrounds, powShuffleBackgrounds, rng);
    ShuffleOnlySelected(allBackgrounds, allBackgrounds, (n, k) => { var v = Data.Backgrounds[k]; Data.Backgrounds[k] = Data.Backgrounds[n]; Data.Backgrounds[n] = v; }, rng);

    for (int i = 0; i < originalBackgrounds.Count; i++) bgMap[originalBackgrounds[i]] = Data.Backgrounds[i];

    foreach (var room in Data.Rooms)
    {
        if (room == null) continue;
        
        if (room.Backgrounds != null)
        {
            foreach (var bg in room.Backgrounds)
            {
                if (bg != null && bg.BackgroundDefinition != null)
                {
                    if (bgMap.TryGetValue(bg.BackgroundDefinition, out var newBg))
                        bg.BackgroundDefinition = newBg;
                }
            }
        }
        
        if (room.Tiles != null)
        {
            foreach (var tile in room.Tiles)
            {
                if (tile != null && tile.BackgroundDefinition != null)
                {
                    if (bgMap.TryGetValue(tile.BackgroundDefinition, out var newBg))
                        tile.BackgroundDefinition = newBg;
                }
            }
        }
    }
}

if (optShuffleAudioMixed)
{
    List<int> allAudio = new List<int>();
    for (int i = 0; i < Data.Sounds.Count; i++) allAudio.Add(i);
    SelectSome(allAudio, powShuffleAudioMixed, rng);
    ShuffleOnlySelected(allAudio, allAudio, (n, k) => { var v = Data.Sounds[k]; Data.Sounds[k] = Data.Sounds[n]; Data.Sounds[n] = v; }, rng);
}
else if (optShuffleBGM || optShuffleSE)
{
    List<int> bgmList = new List<int>();
    List<int> seList = new List<int>();

    for (int i = 0; i < Data.Sounds.Count; i++)
    {
        string name = Data.Sounds[i].Name.Content.ToLower();
        if (name.StartsWith("mus") || name.Contains("music") || name.StartsWith("abc_") || name.StartsWith("bgm"))
            bgmList.Add(i);
        else
            seList.Add(i);
    }

    if (optShuffleBGM)
    {
        SelectSome(bgmList, powShuffleBGM, rng);
        ShuffleOnlySelected(bgmList, bgmList, (n, k) => { var v = Data.Sounds[k]; Data.Sounds[k] = Data.Sounds[n]; Data.Sounds[n] = v; }, rng);
    }
    if (optShuffleSE)
    {
        SelectSome(seList, powShuffleSE, rng);
        ShuffleOnlySelected(seList, seList, (n, k) => { var v = Data.Sounds[k]; Data.Sounds[k] = Data.Sounds[n]; Data.Sounds[n] = v; }, rng);
    }
}

if (optShuffleFonts)
{
    List<int> allFonts = new List<int>();
    for (int i = 0; i < Data.Fonts.Count; i++) allFonts.Add(i);
    SelectSome(allFonts, powShuffleFonts, rng);
    ShuffleOnlySelected(allFonts, allFonts, (n, k) => { var v = Data.Fonts[k]; Data.Fonts[k] = Data.Fonts[n]; Data.Fonts[n] = v; }, rng);
}

if (optShuffleDialogs)
{
    List<int> normalLines = new List<int>();
    List<string> normalTerminators = new List<string>();
    List<string> normalContents = new List<string>();

    List<int> choiceLines = new List<int>();
    List<string> choiceTerminators = new List<string>();
    List<string> choiceContents = new List<string>();

    for (int i = 0; i < Data.Strings.Count; i++)
    {
        var str = Data.Strings[i].Content;
        if (str.Length > 3 && !str.StartsWith("gml_") && !str.StartsWith("obj_") && !str.StartsWith("spr_") && !str.StartsWith("snd_"))
        {
            if (str.Contains(" ") || str.Contains("＊") || str.Contains("*") || str.Contains("　"))
            {
                string term = "";
                string content = str;
                
                Match m = Regex.Match(str, @"((?:\\[a-zA-Z0-9]*|\^[0-9]*|/|%|\*|\s)+)$");
                if (m.Success)
                {
                    term = m.Groups[1].Value;
                    content = str.Substring(0, str.Length - term.Length);
                }
                
                if (Regex.IsMatch(str, @"\\>[0-9]"))
                {
                    choiceLines.Add(i);
                    choiceTerminators.Add(term);
                    choiceContents.Add(content);
                }
                else
                {
                    normalLines.Add(i);
                    normalTerminators.Add(term);
                    normalContents.Add(content);
                }
            }
        }
    }

    List<int> activeNormalIndices = Enumerable.Range(0, normalLines.Count).ToList();
    SelectSome(activeNormalIndices, powShuffleDialogs, rng);

    List<string> shuffledNormalContents = new List<string>(normalContents);
    ShuffleOnlySelected(shuffledNormalContents, activeNormalIndices, (n, k) => {
        string temp = shuffledNormalContents[k];
        shuffledNormalContents[k] = shuffledNormalContents[n];
        shuffledNormalContents[n] = temp;
    }, rng);

    for (int j = 0; j < normalLines.Count; j++)
    {
        Data.Strings[normalLines[j]].Content = shuffledNormalContents[j] + normalTerminators[j];
    }

    List<int> activeChoiceIndices = Enumerable.Range(0, choiceLines.Count).ToList();
    SelectSome(activeChoiceIndices, powShuffleDialogs, rng);

    List<string> shuffledChoiceContents = new List<string>(choiceContents);
    ShuffleOnlySelected(shuffledChoiceContents, activeChoiceIndices, (n, k) => {
        string temp = shuffledChoiceContents[k];
        shuffledChoiceContents[k] = shuffledChoiceContents[n];
        shuffledChoiceContents[n] = temp;
    }, rng);

    for (int j = 0; j < choiceLines.Count; j++)
    {
        Data.Strings[choiceLines[j]].Content = shuffledChoiceContents[j] + choiceTerminators[j];
    }
}

if (optShuffleEvents)
{
    List<UndertaleGameObject.EventAction> actionsToSwap = new List<UndertaleGameObject.EventAction>();
    List<UndertaleCode> codesToSwap = new List<UndertaleCode>();

    foreach (var obj in Data.GameObjects)
    {
        if (obj == null || obj.Name == null) continue;
        string objName = obj.Name.Content.ToLower();
        
        if (IsProtected(objName)) continue;

        if (obj.Events != null && obj.Events.Count > 7)
        {
            var evList = obj.Events[7];
            if (evList != null)
            {
                foreach (UndertaleGameObject.Event ev in evList)
                {
                    if (ev.EventSubtype == 10) 
                    {
                        if (ev.Actions.Count == 1 && ev.Actions[0].CodeId != null)
                        {
                            actionsToSwap.Add(ev.Actions[0]);
                            codesToSwap.Add(ev.Actions[0].CodeId);
                        }
                    }
                }
            }
        }
    }

    int codeCount = codesToSwap.Count;
    while (codeCount > 1)
    {
        codeCount--;
        int k = rng.Next(codeCount + 1);
        var temp = codesToSwap[k];
        codesToSwap[k] = codesToSwap[codeCount];
        codesToSwap[codeCount] = temp;
    }
    for (int i = 0; i < actionsToSwap.Count; i++)
    {
        if (rng.NextDouble() < powShuffleEvents) actionsToSwap[i].CodeId = codesToSwap[i];
    }
}

if (optShufflePaths)
{
    List<int> allPaths = new List<int>();
    for (int i = 0; i < Data.Paths.Count; i++) allPaths.Add(i);
    SelectSome(allPaths, powShufflePaths, rng);
    ShuffleOnlySelected(allPaths, allPaths, (n, k) => { var v = Data.Paths[k]; Data.Paths[k] = Data.Paths[n]; Data.Paths[n] = v; }, rng);
}

// -------------------------------------------------------------
if (optCorruptObjSprite)
{
    foreach (var obj in Data.GameObjects)
    {
        if (obj is null || obj.Name is null) continue;
        string objName2 = obj.Name.Content.ToLower();
        
        if (objName2.StartsWith("obj_") && !IsProtected(objName2) && rng.NextDouble() < powCorruptObjSprite && Data.Sprites.Count > 0)
        {
            obj.Sprite = Data.Sprites[rng.Next(Data.Sprites.Count)];
        }
    }
}

if (optCorruptRoomBG || optCorruptObjScale)
{
    foreach (var room in Data.Rooms)
    {
        if (room is null || room.Name is null) continue;
        if (room.Name.Content.StartsWith("room_") || room.Name.Content.StartsWith("rm_"))
        {
            if (optCorruptRoomBG)
            {
                foreach (var bg in room.Backgrounds)
                {
                    if (bg != null && bg.BackgroundDefinition != null && rng.NextDouble() < powCorruptRoomBG && Data.Backgrounds.Count > 0)
                        bg.BackgroundDefinition = Data.Backgrounds[rng.Next(Data.Backgrounds.Count)];
                }
            }

            if (optCorruptObjScale)
            {
                foreach (var inst in room.GameObjects)
                {
                    if (inst is null) continue;
                    string instName = inst.ObjectDefinition?.Name?.Content?.ToLower() ?? "";
                    
                    if (IsProtected(instName)) continue;

                    if (rng.NextDouble() < powCorruptObjScale)
                    {
                        inst.ScaleX = (float)(rng.NextDouble() * 4.0 - 2.0);
                        inst.ScaleY = (float)(rng.NextDouble() * 4.0 - 2.0);
                    }
                }
            }
        }
    }
}

// -------------------------------------------------------------
try
{
    UndertaleModLib.Compiler.CodeImportGroup importGroup = new UndertaleModLib.Compiler.CodeImportGroup(Data)
    {
        ThrowOnNoOpFindReplace = false
    };

    string safePatch1 = "stringno++; if (stringno >= array_length_1d(mystring)) { instance_destroy(); exit; }";
    string safePatch2 = "stringno += 1; if (stringno >= array_length_1d(mystring)) { instance_destroy(); exit; }";

    foreach (var code in Data.Code)
    {
        if (code.Name == null) continue;
        string cName = code.Name.Content;
        
        if (cName.StartsWith("gml_Object_obj_base_writer_") || cName.StartsWith("gml_Object_obj_writer_"))
        {
            importGroup.QueueFindReplace(code, "stringno++", safePatch1);
            importGroup.QueueFindReplace(code, "stringno += 1", safePatch2);
            importGroup.QueueFindReplace(code, "stringno ++", safePatch1);
        }
    }

    importGroup.Import();
}
catch (Exception ex)
{
    ScriptMessage("Text Bounds Safety Patch Warning: " + ex.Message);
}

string finalMsg = "* CUSTOM CORRUPTION APPLIED SUCCESSFULLY *\n\n[履歴ログの保存先]\n" + logSavedPath;
ScriptMessage(finalMsg);