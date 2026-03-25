using System;
using System.Drawing;
using System.Windows.Forms;
using UndertaleModLib.Models;
using UndertaleModLib.Compiler;
using System.Collections.Generic;
using System.Linq;

EnsureDataLoaded();

if (Data.GeneralInfo.Name.Content != "NXTALE" && !Data.GeneralInfo.Name.Content.StartsWith("UNDERTALE")) 
{
    ScriptMessage("警告: このスクリプトはUNDERTALE専用に調整されています。");
}

try
{
    UndertaleModLib.Compiler.CodeImportGroup importGroup = new(Data)
    {
        ThrowOnNoOpFindReplace = false
    };

    const string oldStr = "if (global.debug == 1)";
    const string newStr = "if (true)";
    int queuedCount = 0;

    using (Form form = new Form())
    {
        form.Text = "DebugFunctionsToggle";
        form.Size = new Size(780, 600);
        form.MinimumSize = new Size(500, 400);
        form.StartPosition = FormStartPosition.CenterScreen;

        Label lblInfo = new Label() 
        { 
            Text = "　チェックを入れた項目の「if (global.debug == 1)」を「if (true)」に強制的に書き換えます",
            Location = new Point(15, 10), AutoSize = true, Font = new Font("Meiryo", 9, FontStyle.Bold)
        };

        TreeView tv = new TreeView();
        tv.Location = new Point(15, 55);
        tv.Size = new Size(730, 440);
        tv.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        tv.CheckBoxes = true;
        tv.Font = new Font("Meiryo", 9);
        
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

        // ====================== ツリー構築 ======================

        TreeNode funNode = tv.Nodes.Add("【イベント・システムフラグ強制】");
        TreeNode gasterNode = funNode.Nodes.Add("ガスターのフォロワー等出現 (Fun値無視)");
        gasterNode.Nodes.Add("ガスターのフォロワー a, b, c").Tag = new string[] { "gml_Object_obj_gaster_follower_a_Create_0", "gml_Object_obj_gaster_follower_b_Create_0", "gml_Object_obj_gaster_follower_c_Create_0" };
        gasterNode.Nodes.Add("モンスターの子 (mkid_goner)").Tag = "gml_Object_obj_mkid_goner_Create_0";
        
        funNode.Nodes.Add("間違い電話イベント強制発生").Tag = "gml_Object_obj_otherphonecall_Create_0";
        funNode.Nodes.Add("Uキー: アンダインからの電話を有効化 (flag[465])").Tag = "gml_Object_obj_mainchara_KeyPress_85";
        funNode.Nodes.Add("Mキー: マーダーレベル (殺害Lv) を増加").Tag = "gml_Object_obj_mainchara_KeyPress_77";
        funNode.Nodes.Add("F3キー: system_information_962生成 (Gルート完遂フラグ)").Tag = "gml_Object_obj_time_KeyPress_114";
        funNode.Nodes.Add("画面左上にデバッグ情報(プレイ時間等)を常時表示").Tag = "gml_Object_obj_time_Draw_64";

        TreeNode moveNode = tv.Nodes.Add("【フィールド移動・ワープ】");
        moveNode.Nodes.Add("F10キー: 壁抜け (Phasing) ON/OFF").Tag = "gml_Object_obj_mainchara_KeyPress_121";
        moveNode.Nodes.Add("Backspace長押し: 移動速度アップ").Tag = "gml_Object_obj_mainchara_Step_0";
        
        TreeNode warpNode = moveNode.Nodes.Add("ルーム移動・ワープ系");
        warpNode.Nodes.Add("Insert / Deleteキー: 次 / 前のルームへワープ").Tag = new string[] { "gml_Object_obj_mainchara_KeyPress_45", "gml_Object_obj_mainchara_KeyPress_46" };
        warpNode.Nodes.Add("6 + (F/W/T/E/R/Y)キー: 特定ルームへワープ").Tag = "gml_Object_obj_mainchara_KeyPress_54";
        warpNode.Nodes.Add("F11キー: water1 へワープ").Tag = "gml_Object_obj_mainchara_KeyPress_122";
        warpNode.Nodes.Add("F12キー: 現在のルームをリスタート").Tag = "gml_Object_obj_mainchara_KeyPress_123";

        TreeNode utilNode = tv.Nodes.Add("【システム便利機能】");
        utilNode.Nodes.Add("S / Lキー: どこでもセーブ / ロード").Tag = new string[] { "gml_Object_obj_mainchara_Keyboard_83", "gml_Object_obj_mainchara_Keyboard_76" };
        utilNode.Nodes.Add("0 ～ 4キー: セーブファイルスロット選択").Tag = new string[] { "gml_Object_obj_mainchara_KeyPress_48", "gml_Object_obj_mainchara_KeyPress_49", "gml_Object_obj_mainchara_KeyPress_50", "gml_Object_obj_mainchara_KeyPress_51", "gml_Object_obj_mainchara_KeyPress_52" };
        utilNode.Nodes.Add("P / F / Wキー: ルームスピード変更トグル・高速化・スロー化").Tag = new string[] { "gml_Object_obj_mainchara_KeyPress_80", "gml_Object_obj_time_Step_1" };
        utilNode.Nodes.Add("Rキー: 長押し/連打で強制リセット").Tag = "gml_Object_obj_time_Step_1";
        utilNode.Nodes.Add("F9キー: 全サウンド強制停止").Tag = "gml_Object_obj_mainchara_KeyPress_120";
        utilNode.Nodes.Add("Vキー: 当たり判定(Collision box)の可視化").Tag = "gml_Object_obj_solidparent_KeyPress_86";

        TreeNode boxNode = utilNode.Nodes.Add("四次元ボックス・所持金");
        boxNode.Nodes.Add("F7キー: 所持金 +500G").Tag = "gml_Object_obj_mainchara_KeyPress_118";
        boxNode.Nodes.Add("Gキー: 四次元ボックスを通常モードで開く").Tag = "gml_Object_obj_mainchara_KeyPress_71";
        boxNode.Nodes.Add("O(オー) / I(アイ)キー: 取り出し専用 / 預け専用で開く").Tag = new string[] { "gml_Object_obj_mainchara_KeyPress_79", "gml_Object_obj_mainchara_KeyPress_73" };

        TreeNode shopNode = tv.Nodes.Add("【ショップ関連】");
        shopNode.Nodes.Add("スノーフルのショップ: Gキーで所持金5000G").Tag = "gml_Object_obj_shop2_Draw_0";
        shopNode.Nodes.Add("ガーソン(滝の裏): Gキーで5000G, Kキーでテミー村へ").Tag = "gml_Object_obj_shop3_Draw_0";
        shopNode.Nodes.Add("テミー村: Gキーで5000G, Bキーでフラグ進行, Lキーでガーソンへ").Tag = "gml_Object_obj_shop4_Draw_0";
        shopNode.Nodes.Add("アリゲッティ＆キャッティ: Gキーで所持金5000G").Tag = "gml_Object_obj_shop5_Draw_0";
        shopNode.Nodes.Add("アリゲッティ: Space/Bキーで表情等切り替え").Tag = "gml_Object_obj_shopkeeper_bratty_Draw_0";
        shopNode.Nodes.Add("キャッティ: Spaceキーで表情等切り替え").Tag = "gml_Object_obj_shopkeeper_catty_Draw_0";

        TreeNode battleNode = tv.Nodes.Add("【バトル一般・ステータス】");
        battleNode.Nodes.Add("PageDownキー: 攻撃力(Attack)を 999 に").Tag = "gml_Object_obj_mainchara_KeyPress_34";
        battleNode.Nodes.Add("Endキー: モンスターの物語イベント(battlerstory)戦闘").Tag = "gml_Object_obj_mainchara_KeyPress_35";
        battleNode.Nodes.Add("Homeキー: 現在のグループと通常戦闘").Tag = "gml_Object_obj_mainchara_KeyPress_36";
        
        TreeNode inBattleNode = battleNode.Nodes.Add("戦闘中の操作");
        inBattleNode.Nodes.Add("Deleteキー: HPを 999 に回復").Tag = "gml_Object_obj_battlecontroller_KeyPress_46";
        inBattleNode.Nodes.Add("F6キー: Mercyを0に、攻撃力を999に設定").Tag = "gml_Object_obj_battlecontroller_KeyPress_117";
        inBattleNode.Nodes.Add("1 / 2キー: バトルスピード 半減 / 倍速").Tag = new string[] { "gml_Object_obj_battlecontroller_KeyPress_49", "gml_Object_obj_battlecontroller_KeyPress_50" };
        inBattleNode.Nodes.Add("8 / 9キー: ターンタイマー減少(敵ターン短縮) / 増加(延長)").Tag = new string[] { "gml_Object_obj_battlecontroller_Keyboard_56", "gml_Object_obj_battlecontroller_Keyboard_57" };

        TreeNode bossNode = tv.Nodes.Add("【特殊ボス戦・テスト機能】");
        
        TreeNode papyrusNode = bossNode.Nodes.Add("パピルス戦");
        papyrusNode.Nodes.Add("Spaceキー: セリフ・攻撃スキップ").Tag = "gml_Object_obj_papyrusboss_KeyPress_32";
        papyrusNode.Nodes.Add("O(オー) / Pキー: 攻撃パターンの順番を戻す / 進める").Tag = new string[] { "gml_Object_obj_papyrusboss_KeyPress_79", "gml_Object_obj_papyrusboss_KeyPress_80" };

        TreeNode undyneNode = bossNode.Nodes.Add("アンダイン戦");
        undyneNode.Nodes.Add("通常: 7キーでHP999回復, Aキーで攻撃順を戻す").Tag = new string[] { "gml_Object_obj_undyneboss_KeyPress_55", "gml_Object_obj_undyneboss_KeyPress_65" };
        undyneNode.Nodes.Add("ふじみのアンダイン: 7キーでHP999回復, Aキーで攻撃順を戻す").Tag = new string[] { "gml_Object_obj_undyne_ex_KeyPress_55", "gml_Object_obj_undyne_ex_KeyPress_65" };
        undyneNode.Nodes.Add("逃走中(水飲み場前等): KキーでHP999回復").Tag = "gml_Object_obj_undyneencounter3_KeyPress_75";
        undyneNode.Nodes.Add("Spaceキー: 遭遇前イベント強制開始").Tag = "gml_Object_obj_undynetrigger_boss_KeyPress_32";
        undyneNode.Nodes.Add("槍防衛: S/Aキーでレッスン(難易度)を戻す/進める").Tag = new string[] { "gml_Object_obj_spearblocker_KeyPress_83", "gml_Object_obj_spearblocker_KeyPress_65" };
        undyneNode.Nodes.Add("槍防衛: Ctrl+2で緑ハート時の槍生成レート変更").Tag = "gml_Object_obj_greenspeargen_Draw_0";
        undyneNode.Nodes.Add("槍防衛: Space+矢印キーで波打ちエフェクト調整").Tag = "gml_Object_obj_undynesiner2_Draw_0";

        TreeNode madNode = bossNode.Nodes.Add("ぷんすかマネキン戦");
        madNode.Nodes.Add("Aキー: HPを180にしてフェーズ進行").Tag = "gml_Object_obj_maddummy_KeyPress_65";
        madNode.Nodes.Add("デバッグ文字(HP等)の表示").Tag = "gml_Object_obj_maddummy_Draw_0";

        TreeNode muffetNode = bossNode.Nodes.Add("マフェット戦");
        muffetNode.Nodes.Add("A / Dキー: ターンの逆行/進行").Tag = "gml_Object_obj_spiderb_Step_0";

        TreeNode mettaNode = bossNode.Nodes.Add("メタトン戦");
        mettaNode.Nodes.Add("クイズ: Spaceでイベント実行, Nで質問スキップ").Tag = new string[] { "gml_Object_obj_questionasker_KeyPress_32", "gml_Object_obj_questionasker_KeyPress_78" };
        mettaNode.Nodes.Add("メタトンEX: A / Sキーでターン逆行/進行").Tag = "gml_Object_obj_mettatonex_Draw_0";

        TreeNode asgoreNode = bossNode.Nodes.Add("アズゴア戦");
        asgoreNode.Nodes.Add("A / Sキー: ターンの逆行/進行").Tag = "gml_Object_obj_asgoreb_Draw_0";
        asgoreNode.Nodes.Add("アズゴア登場イントロの進行フラグ(自動インクリメント)").Tag = "gml_Object_obj_asgore_finalintro_Other_22";

        TreeNode floweyNode = bossNode.Nodes.Add("フォトショップフラウィ戦");
        floweyNode.Nodes.Add("★ 関連ファイル一括解放 (obj_flowey_master_...)").Tag = "PREFIX:gml_Object_obj_flowey_master_";
        floweyNode.Nodes.Add("Kキー: 水色ソウル (おもちゃのナイフ) 戦へ").Tag = "gml_Object_obj_flowey_master_KeyPress_75";
        floweyNode.Nodes.Add("Gキー: 橙ソウル (タフなてぶくろ) 戦へ").Tag = "gml_Object_obj_flowey_master_KeyPress_71";
        floweyNode.Nodes.Add("O(オー)キー: 紫ソウル (やぶれたノート) 戦へ").Tag = "gml_Object_obj_flowey_master_KeyPress_79";
        floweyNode.Nodes.Add("Pキー: 緑ソウル (こげたフライパン) 戦へ").Tag = "gml_Object_obj_flowey_master_KeyPress_80";
        floweyNode.Nodes.Add("Jキー: 黄ソウル (からっぽのピストル) 戦へ").Tag = "gml_Object_obj_flowey_master_KeyPress_74";
        floweyNode.Nodes.Add("I(アイ)キー: イントロからリスタート").Tag = "gml_Object_obj_flowey_master_KeyPress_73";
        floweyNode.Nodes.Add("Homeキー: 即座に大ダメージ").Tag = "gml_Object_obj_flowey_master_KeyPress_36";
        floweyNode.Nodes.Add("PageUpキー: バトルフェーズ・ソウル進行").Tag = "gml_Object_obj_flowey_master_KeyPress_33";
        floweyNode.Nodes.Add("Shiftキー: ソウル救出進行度アップ").Tag = "gml_Object_obj_flowey_master_KeyPress_16";
        floweyNode.Nodes.Add("Qキー: イントロスキップ・戦闘開始").Tag = "gml_Object_obj_flowey_master_KeyPress_81";
        floweyNode.Nodes.Add("Wキー: 画面崩壊・リセット演出発生").Tag = "gml_Object_obj_flowey_master_KeyPress_87";
        floweyNode.Nodes.Add("Aキー: 火炎放射 発動トグル").Tag = "gml_Object_obj_flowey_master_KeyPress_65";
        floweyNode.Nodes.Add("Bキー: カオスボム 発動").Tag = "gml_Object_obj_flowey_master_KeyPress_66";
        floweyNode.Nodes.Add("Fキー: 十字の手裏剣弾 生成").Tag = "gml_Object_obj_flowey_master_KeyPress_70";
        floweyNode.Nodes.Add("Hキー: 指鉄砲 攻撃").Tag = "gml_Object_obj_flowey_master_Keyboard_72";
        floweyNode.Nodes.Add("Nキー: 核爆弾 攻撃").Tag = "gml_Object_obj_flowey_master_KeyPress_78";
        floweyNode.Nodes.Add("Mキー: 歯のボール 攻撃").Tag = "gml_Object_obj_flowey_master_KeyPress_77";
        floweyNode.Nodes.Add("Vキー: 巨大なツル 攻撃").Tag = "gml_Object_obj_flowey_master_Keyboard_86";
        floweyNode.Nodes.Add("S / Lキー: バトル状態をセーブ / ロード").Tag = new string[] { "gml_Object_obj_flowey_master_KeyPress_83", "gml_Object_obj_flowey_master_KeyPress_76" };
        floweyNode.Nodes.Add("画面右下「debug」文字表示").Tag = "gml_Object_obj_flowey_master_Draw_0";
        floweyNode.Nodes.Add("R / Eキー: 目の攻撃進行 (フリップアイ/レフトアイ)").Tag = new string[] { "gml_Object_obj_floweyx_flipeye_Draw_0", "gml_Object_obj_floweyx_lefteye_Draw_0" };
        floweyNode.Nodes.Add("Ctrl+1 / 2キー: 口のモード変更 / 笑う").Tag = "gml_Object_obj_floweyx_mouth_Draw_0";
        floweyNode.Nodes.Add("C / Xキー: パイプのフラッシュ色変更").Tag = new string[] { "gml_Object_obj_floweypipetest_2_Draw_0", "gml_Object_obj_floweypipetest_3_Draw_0" };

        TreeNode asrielNode = bossNode.Nodes.Add("アズリエル戦");
        asrielNode.Nodes.Add("U / Iキー: アズリエル戦のターン逆行/進行").Tag = "gml_Object_obj_asrielb_Draw_0";
        asrielNode.Nodes.Add("Sキー: スター・ブレイジング 発動").Tag = "gml_Object_obj_asriel_body_Draw_0";
        asrielNode.Nodes.Add("Bキー: ショッカー・ブレイカー 発動").Tag = "gml_Object_obj_asriel_body_Draw_0";
        asrielNode.Nodes.Add("Wキー: カオス・セイバー 発動").Tag = "gml_Object_obj_asriel_body_Draw_0";
        asrielNode.Nodes.Add("Gキー: カオス・バスター 発動").Tag = "gml_Object_obj_asriel_body_Draw_0";
        asrielNode.Nodes.Add("Hキー: ハイパー・ゴナー 発動").Tag = "gml_Object_obj_asriel_body_Draw_0";
        asrielNode.Nodes.Add("Space / Ctrl+2: 浮遊位置の調整").Tag = "gml_Object_obj_asriel_body_Draw_0";
        asrielNode.Nodes.Add("Spaceキー: 最終形態の攻撃(ウルトラ弾)を即生成").Tag = "gml_Object_obj_ultimagen_Keyboard_32";
        asrielNode.Nodes.Add("最終形態(afinal)の演出デバッグ").Tag = "gml_Object_obj_afinal_body_Draw_0";

        TreeNode miscNode = tv.Nodes.Add("【その他・マイナー】");
        miscNode.Nodes.Add("Jキー: 暗闇サンズのイベント進行").Tag = "gml_Object_obj_darksans1_KeyPress_74";
        miscNode.Nodes.Add("Jキー: 弾の成長トグル (loopbulletgrow)").Tag = "gml_Object_blt_loopbulletgrow_KeyPress_74";
        miscNode.Nodes.Add("Jキー: レッサードッグの首伸ばし").Tag = "gml_Object_obj_lesserdoge_KeyPress_74";
        miscNode.Nodes.Add("Spaceキー: グレータードッグを画面外へ退場").Tag = "gml_Object_obj_greatdogbody_Step_0";
        miscNode.Nodes.Add("3キー: シャイレーンの感情段階(emotion)進行").Tag = "gml_Object_obj_shyren_KeyPress_51";
        miscNode.Nodes.Add("Spaceキー: 水たまり(puddle)に専用スプライトを映す").Tag = "gml_Object_obj_puddle_Draw_0";
        miscNode.Nodes.Add("捨てられたキッシュのベンチ: デバッグ文字表示").Tag = "gml_Object_obj_quicheguilt_Draw_0";
        miscNode.Nodes.Add("モンスターの子イベント: デバッグ文字表示").Tag = "gml_Object_obj_monsterkidtrigger6_Draw_0";
        miscNode.Nodes.Add("Space+矢印キー: 画面の波打ち(generalsiner)調整").Tag = "gml_Object_obj_generalsiner_Draw_0";

        tv.ExpandAll();

        Button btnApply = new Button() 
        { 
            Text = "選択した特権を解放！", 
            Size = new Size(240, 40), 
            Font = new Font(form.Font, FontStyle.Bold), BackColor = Color.LightBlue 
        };
        btnApply.Location = new Point((form.ClientSize.Width - btnApply.Width) / 2, form.ClientSize.Height - btnApply.Height - 15);
        btnApply.Anchor = AnchorStyles.Bottom;

        form.Controls.AddRange(new Control[] { lblInfo, tv, btnApply });

        List<string> selectedTargets = new List<string>();

        btnApply.Click += (s, e) =>
        {
            selectedTargets.Clear();
            void Collect(TreeNodeCollection nodes)
            {
                foreach (TreeNode node in nodes)
                {
                    if (node.Checked)
                    {
                        if (node.Tag is string t && !string.IsNullOrEmpty(t)) selectedTargets.Add(t);
                        else if (node.Tag is string[] arr)
                            selectedTargets.AddRange(arr);
                    }
                    Collect(node.Nodes);
                }
            }
            Collect(tv.Nodes);

            form.DialogResult = DialogResult.OK;
            form.Close();
        };

        if (form.ShowDialog() != DialogResult.OK || selectedTargets.Count == 0)
        {
            ScriptMessage("キャンセルされました。");
            return;
        }

        selectedTargets = selectedTargets.Distinct().ToList();

        foreach (var target in selectedTargets)
        {
            if (target.StartsWith("PREFIX:"))
            {
                string prefix = target.Substring(7);
                foreach (var code in Data.Code.Where(c => c.Name.Content.StartsWith(prefix)))
                {
                    if (code != null)
                    {
                        importGroup.QueueFindReplace(code, oldStr, newStr);
                        queuedCount++;
                    }
                }
            }
            else
            {
                var code = Data.Code.ByName(target);
                if (code != null)
                {
                    importGroup.QueueFindReplace(code, oldStr, newStr);
                    queuedCount++;
                }
            }
        }

        if (queuedCount == 0)
        {
            ScriptMessage("対象のコードが見つかりませんでした。");
            return;
        }

        importGroup.Import();
        // 完了メッセージを表示
        ScriptMessage($"完了しました！\n\n解放されたカテゴリ: {selectedTargets.Count}個\n書き換えられたコード箇所: {queuedCount}箇所\n");
    }
}
catch (Exception e)
{
    ScriptError("エラーが発生しました: " + e.Message);
}