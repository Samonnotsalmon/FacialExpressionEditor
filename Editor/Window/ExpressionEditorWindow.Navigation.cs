using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Samon.FacialExpressionEditor.Editor
{
    internal partial class ExpressionEditorWindow
    {
        private const string FoldKey = "NSL.FEE.NavigationCollapsed";
        private bool _partLibrary;
        private Vector2 _navScroll;
        private bool ShowLibrary => _tab == Tab.Menu || (_tab == Tab.Parts && _partLibrary);
        private bool Collapsed => EditorPrefs.GetBool(FoldKey, false);
        private float NavWidth => Collapsed ? 66f : 136f;

        internal static void OpenPage(FacialExpressionAvatar avatar, Tab tab)
        {
            Open(avatar);
            var window = GetWindow<ExpressionEditorWindow>();
            if (tab == Tab.Afk) window._showAfkDetails = true;
            if (tab == Tab.Menu) window._organizeMenu = false;
            if (tab == Tab.Parts) window._partLibrary = false;
            window.SwitchPage(tab);
        }

        private void Navigate(Tab tab)
        {
            GUI.FocusControl(null);
            SwitchPage(tab);
            GUIUtility.ExitGUI();
        }

        private void SwitchPage(Tab tab)
        {
            if (tab == Tab.Afk) _showAfkDetails = _issues.Any(x => x.tab == tab) || _showAfkDetails;
            EndFlagDrag();
            if (_tab != tab)
            {
                InvalidateDetailPreview();
                _detailScroll = Vector2.zero;
                _motionPreview = null;
                if (_selectionKind == SelectionKind.OriginalClip || _tab == Tab.Parts || tab == Tab.Parts ||
                    (tab == Tab.Face && _selectionKind != SelectionKind.Expression))
                    Select(SelectionKind.None, null, null);
            }
            _tab = tab;
            _centerScroll = Vector2.zero;
            Repaint();
        }

        private void DrawNavigation()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(NavWidth)))
            {
                var compact = Collapsed;
                if (GUILayout.Button(new GUIContent(compact ? "»" : "«  折りたたむ", "左メニューの幅を変更")))
                {
                    EditorPrefs.SetBool(FoldKey, !compact);
                    Navigate(_tab);
                }
                _navScroll = EditorGUILayout.BeginScrollView(_navScroll);
                void Group(string title)
                {
                    EditorGUILayout.Space(6);
                    if (!compact) EditorGUILayout.LabelField(title, EditorStyles.miniBoldLabel, GUILayout.Width(108));
                }
                void Item(Tab tab, string shortName)
                {
                    var issue = _issues.Any(x => x.tab == tab);
                    var label = TabLabels[(int)tab];
                    var content = new GUIContent((compact ? shortName : label) + (issue ? " !" : ""), label);
                    if (GUILayout.Toggle(_tab == tab, content, "Button", GUILayout.Height(26),
                        GUILayout.Width(compact ? 44 : 110)) && _tab != tab) Navigate(tab);
                }
                Item(Tab.Home, "家");
                Group("表情設定");
                Item(Tab.Menu, "割当");
                Item(Tab.Face, "動作");
                Item(Tab.Parts, "部品");
                Group("アバター設定");
                Item(Tab.Setup, "基本");
                Item(Tab.Blink, "瞬");
                Item(Tab.Mouth, "口");
                Item(Tab.Eyes, "視線");
                Item(Tab.Lip, "声");
                Group("モーション連携");
                Item(Tab.Afk, "AFK");
                Item(Tab.AfkContacts, "他");
                Item(Tab.Mmd, "MMD");
                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawHome(ExpressionSet set)
        {
            EditorGUILayout.LabelField("Play前の確認", EditorStyles.boldLabel);
            if (!PlacedInScene)
                EditorGUILayout.HelpBox("シーンへの配置は未確認です。使用するアバターの中に配置し、シーン側の設定を開いてください。", MessageType.Info);
            if (PlacedInScene && _issues.Count == 0)
                EditorGUILayout.HelpBox("確認対象の必須設定に不足はありません。シーンでPlayして動作を確認してください。", MessageType.Info);
            foreach (var issue in _issues)
            {
                EditorGUILayout.HelpBox(issue.message, MessageType.Error);
                if (issue.tab != Tab.Home && GUILayout.Button(TabLabels[(int)issue.tab] + " を開く")) Navigate(issue.tab);
            }
            if (_legacyReactionWarnings.Count > 0 && GUILayout.Button("旧反応の設定データを選択")) Selection.activeObject = set;
            if (_writeDefaultsWarning != null)
            {
                EditorGUILayout.HelpBox("注意（ビルド可）　" + _writeDefaultsWarning, MessageType.Warning);
                if (GUILayout.Button("MMD を確認")) Navigate(Tab.Mmd);
            }
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("機能の使用状況", EditorStyles.boldLabel);
            void Row(Tab tab, string value)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(TabLabels[(int)tab], GUILayout.Width(130))) Navigate(tab);
                    EditorGUILayout.LabelField(_issues.Any(x => x.tab == tab) ? "要設定" : value, EditorStyles.wordWrappedLabel);
                }
            }
            Row(Tab.Menu, $"メニュー内のセット {set.menu.Count(n => n.kind == MenuNodeKind.GestureSet)} 件・固定 {set.menu.Count(n => n.kind == MenuNodeKind.Expression)} 件");
            Row(Tab.Face, $"使用表情 {ExpressionSetUtility.AssignedExpressions(set).Count} 件");
            Row(Tab.Parts, $"{set.parts.Count} 件");
            Row(Tab.Setup, $"対象の顔メッシュ {set.faceMeshPaths.Count} 件");
            Row(Tab.Blink, set.UsesExistingBlink && set.blinkAnimation ? set.blinkAnimation.name :
                set.blinkPose ? "専用の目閉じ" : set.customBlink ? "指定したシェイプキー" : "Descriptor の目閉じ");
            Row(Tab.Mouth, MouthMorphsInUse(set).Count > 0 ? "設定あり" : "未使用（任意）");
            Row(Tab.Eyes, set.manualEyeLook ? "手動操作 ON" : "手動操作 OFF");
            Row(Tab.Lip, LipSyncProfileUtility.Resolve(_avatar)?.enabled == true ? "対象切り替え ON" : "対象切り替え OFF");
            var rules = MotionIntegration.Rules(set, Descriptor);
            Row(Tab.Afk, rules.Any(r => r.enabled && IsAfkRule(r)) ? "優先条件 ON" : "優先条件 OFF");
            Row(Tab.AfkContacts, $"有効な条件 {rules.Count(r => r.enabled && !IsAfkRule(r))} 件");
            Row(Tab.Mmd, set.mmdConvertFaceToBody ? set.mmdFacePath + " → Body" : "Body変換 OFF");
        }
    }
}
