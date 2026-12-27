using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Samon.FacialExpressionEditor.Editor
{
    internal partial class ExpressionEditorWindow
    {
        private const float MenuRowHeight = 40f;
        private const float MenuIndent = 18f;
        private const string MenuNodeDragKey = "FacialExpressionEditor.MenuNode";

        // Use node IDs because validation builds its plan on a disposable copy.
        internal sealed class SelectionPages
        {
            internal readonly Dictionary<string, string> Starts = new Dictionary<string, string>();
            internal readonly Dictionary<string, int> Counts = new Dictionary<string, int>();

            internal void Clear()
            {
                Starts.Clear();
                Counts.Clear();
            }

            internal void Collect(ExpressionSet set, BuildPlan plan)
            {
                // A single non-empty set without fixed entries is flattened into 表情選択.
                if (!plan.UsesEmoteParameter || (plan.Modes.Count(m => m.Emotes.Count > 0) == 1 &&
                    !set.menu.Any(n => n.kind == MenuNodeKind.Expression && set.FindExpression(n.expressionId) != null))) return;

                bool Visit(string parent, string name)
                {
                    var items = new List<MenuNode>();
                    foreach (var node in ExpressionSetUtility.Children(set, parent))
                    {
                        bool included = node.kind == MenuNodeKind.Folder ? Visit(node.id, node.name) :
                            node.kind == MenuNodeKind.Expression ? set.FindExpression(node.expressionId) != null :
                            plan.ModeOf(node)?.Emotes.Count > 0;
                        if (included) items.Add(node);
                    }
                    if (items.Count == 0) return false;
                    // 固定解除 and Base precede the editable entries only at the root.
                    int offset = parent == "" ? 2 : 0;
                    int remaining = items.Count + offset;
                    var starts = new List<string> { items[0].id };
                    while (remaining > 0)
                    {
                        remaining -= GenerateMenuPass.FirstPageSize(remaining);
                        if (remaining > 0) starts.Add(items[items.Count - remaining].id);
                    }
                    if (starts.Count > 1)
                    {
                        Counts[parent] = starts.Count;
                        for (int i = 0; i < starts.Count; i++)
                            Starts[starts[i]] = $"{i + 1} / {starts.Count} ページ　{name}" +
                                (i == 0 && offset > 0 ? "（固定解除・Baseを含む）" : "");
                    }
                    return true;
                }
                Visit("", "表情選択");
            }
        }

        private string PageSuffix(MenuNode folder) =>
            _report.Pages.Counts.TryGetValue(folder.id, out var count) ? $"　{count}ページ" : "";

        [SerializeField] private string _selectedNodeId;
        [SerializeField] private bool _showSwitchEffect;
        [SerializeField] private bool _showMenuTools;
        private readonly HashSet<string> _collapsedFolders = new HashSet<string>();
        private string _menuDragCandidate;
        [SerializeField] private string _gestureNodeId;
        [SerializeField] private bool _organizeMenu;

        private void DrawAssignmentHeader(ExpressionSet set)
        {
            var sets = ExpressionSetUtility.TreeOrder(set).Select(t => t.node)
                .Where(n => n.kind == MenuNodeKind.GestureSet && set.FindGestureSet(n.gestureSetId) != null).ToList();
            if (!sets.Any(n => n.id == _gestureNodeId))
                _gestureNodeId = (sets.Find(n => n.id == set.defaultModeId) ?? sets.FirstOrDefault())?.id;
            if (sets.Count == 0) return;
            var mode = GUILayout.Toolbar(_organizeMenu ? 1 : 0, new[] { "ジェスチャー", "固定フォルダ・セット管理" });
            if ((mode == 1) != _organizeMenu)
            {
                _organizeMenu = mode == 1;
                Navigate(Tab.Menu);
            }
            if (_organizeMenu) return;
            var index = sets.FindIndex(n => n.id == _gestureNodeId);
            var next = EditorGUILayout.Popup("表情セット", index, sets.Select(n => ExpressionSetUtility.NodeName(set, n)).ToArray());
            if (next >= 0 && next != index)
            {
                _selectedNodeId = _gestureNodeId = sets[next].id;
                Navigate(Tab.Menu);
            }
        }

        private void DrawFixedTargets(ExpressionSet set)
        {
            EditorGUILayout.LabelField("固定用フォルダにドロップ", EditorStyles.boldLabel);
            var folders = ExpressionSetUtility.TreeOrder(set).Where(t => t.node.kind == MenuNodeKind.Folder).ToList();
            if (folders.Count == 0) EditorGUILayout.LabelField("「固定フォルダ・セット管理」で追加できます。", EditorStyles.wordWrappedMiniLabel);
            foreach (var (folder, depth) in folders)
            {
                var rect = GUILayoutUtility.GetRect(0, 24, GUILayout.ExpandWidth(true));
                HandleMenuDrop(set, rect, folder);
                if (GUI.Button(rect, new string('　', depth) + folder.name + PageSuffix(folder) + "  ›", EditorStyles.miniButton))
                {
                    _organizeMenu = true;
                    _selectedNodeId = folder.id;
                    _collapsedFolders.Clear();
                    Navigate(Tab.Menu);
                }
            }
        }

        /// <summary>
        /// 表情メニュー（FaceEmoと同じく、表情セットと固定の表情を「モード」として並べる）と、
        /// 選んだ表情セットのジェスチャーの割り当て。
        /// </summary>
        private void DrawMenuTab(ExpressionSet set)
        {
            var width = CenterWidth;
            var active = set.menu.Find(n => n.kind == MenuNodeKind.GestureSet && n.id == _gestureNodeId);
            if (!_organizeMenu && active != null && set.FindGestureSet(active.gestureSetId) is GestureSet current)
            {
                DrawGestureSetSection(set, current);
                return;
            }
            if (!set.menu.Any(n => n.id == _selectedNodeId))
                _selectedNodeId = (ExpressionSetUtility.DefaultMode(set) ?? set.menu.FirstOrDefault(n => n.kind == MenuNodeKind.GestureSet))?.id;
            _showMenuTools = EditorGUILayout.Foldout(_showMenuTools, "MAメニュー保存・アイコン", true);
            if (_showMenuTools) DrawMenuIconSettings(set);

            _showSwitchEffect = EditorGUILayout.Foldout(_showSwitchEffect, "固定表情への切り替え（瞬き・演出）", true);
            if (_showSwitchEffect)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    DrawSwitchEffect(set, set.fixedSwitchEffect, "切り替え演出を変更");
                    EditorGUILayout.LabelField("固定メニューから表情を選ぶときの演出です。通常のジェスチャー切り替え・動く表情には適用しません。",
                        EditorStyles.wordWrappedMiniLabel);
                }
            }

            EditorGUILayout.LabelField("表情メニュー", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "セットを選択し「ジェスチャー」で左右の手を設定。固定だけに使う表情は一覧からフォルダへドラッグ。★は初期セットです。",
                EditorStyles.wordWrappedMiniLabel);

            var defaultNode = ExpressionSetUtility.DefaultMode(set);
            foreach (var (node, depth) in VisibleMenuRows(set))
            {
                if (_report.Pages.Starts.TryGetValue(node.id, out var label))
                {
                    var divider = GUILayoutUtility.GetRect(width, 22);
                    divider.xMin += depth * MenuIndent + 4;
                    if (Event.current.type == EventType.Repaint)
                        EditorGUI.DrawRect(divider, new Color(0.22f, 0.56f, 0.85f, 0.22f));
                    divider.xMin += 6;
                    GUI.Label(divider, new GUIContent(label, "ゲーム内の「表情選択」で、この下の項目からページが始まります。"), EditorStyles.miniBoldLabel);
                }
                DrawMenuRow(set, node, depth, node == defaultNode, width);
            }

            var endRect = GUILayoutUtility.GetRect(width, 30);
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(endRect, new Color(0, 0, 0, 0.12f));
            GUI.Label(endRect, "ここにドロップすると、メニューの一番下に追加", DropHint);
            HandleMenuDrop(set, endRect, null);

            using (new EditorGUILayout.HorizontalScope())
            {
                var selectedFolder = set.menu.Find(n => n.id == _selectedNodeId && n.kind == MenuNodeKind.Folder);
                var parentId = selectedFolder != null ? selectedFolder.id : "";
                if (GUILayout.Button("表情セットを追加"))
                {
                    var gestureSet = new GestureSet { name = set.gestureSets.Count == 0 ? GestureSet.DefaultName : $"セット{set.gestureSets.Count + 1}" };
                    var node = new MenuNode { kind = MenuNodeKind.GestureSet, gestureSetId = gestureSet.id };
                    Modify(set, "表情セットを追加", () =>
                    {
                        set.gestureSets.Add(gestureSet);
                        ExpressionSetUtility.MoveNode(set, node, parentId, null);
                    });
                    _gestureNodeId = _selectedNodeId = node.id;
                }
                if (GUILayout.Button("フォルダを追加"))
                {
                    var node = new MenuNode { kind = MenuNodeKind.Folder, name = "新しいフォルダ" };
                    Modify(set, "フォルダを追加", () => ExpressionSetUtility.MoveNode(set, node, parentId, null));
                    _selectedNodeId = node.id;
                }
            }

            var folder = set.menu.Find(n => n.id == _selectedNodeId && n.kind == MenuNodeKind.Folder);
            if (folder != null && GUILayout.Button($"「{folder.name}」に固定表情を追加・作成…"))
            {
                var source = _selectionKind == SelectionKind.Expression ? set.FindExpression(_selectedId) : null;
                ShowNewExpressionMenu(set, source, id =>
                {
                    if (!set.menu.Contains(folder)) return;
                    var node = new MenuNode { kind = MenuNodeKind.Expression, expressionId = id };
                    ExpressionSetUtility.MoveNode(set, node, folder.id, null);
                    _collapsedFolders.Remove(folder.id);
                }, folder.name);
            }
            DrawGestureSetsOutsideMenu(set);
        }

        private IEnumerable<(MenuNode node, int depth)> VisibleMenuRows(ExpressionSet set)
        {
            var hiddenUnder = new HashSet<string>();
            foreach (var (node, depth) in ExpressionSetUtility.TreeOrder(set))
            {
                if (!string.IsNullOrEmpty(node.parentId) && hiddenUnder.Contains(node.parentId))
                {
                    hiddenUnder.Add(node.id);
                    continue;
                }
                if (node.kind == MenuNodeKind.Folder && _collapsedFolders.Contains(node.id)) hiddenUnder.Add(node.id);
                yield return (node, depth);
            }
        }

        private void DrawMenuRow(ExpressionSet set, MenuNode node, int depth, bool isDefault, float width)
        {
            var rect = GUILayoutUtility.GetRect(width, MenuRowHeight);
            var selected = node.id == _selectedNodeId;
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(rect.x, rect.y + 1, rect.width, rect.height - 2),
                    selected ? new Color(0.24f, 0.48f, 0.9f, 0.4f) : new Color(0, 0, 0, 0.12f));
            }

            HandleMenuDrop(set, rect, node);

            var expression = node.kind == MenuNodeKind.Expression ? set.FindExpression(node.expressionId) : null;
            HandleMenuDrag(rect, node, expression != null ? expression.clip : null);

            var x = rect.x + 4 + depth * MenuIndent;
            var iconRect = new Rect(x + 14, rect.y + 2, MenuRowHeight - 4, MenuRowHeight - 4);

            switch (node.kind)
            {
                case MenuNodeKind.Folder:
                {
                    var collapsed = _collapsedFolders.Contains(node.id);
                    var open = EditorGUI.Foldout(new Rect(x, rect.y + 11, 14, 18), !collapsed, GUIContent.none);
                    if (open == collapsed)
                    {
                        if (open) _collapsedFolders.Remove(node.id);
                        else _collapsedFolders.Add(node.id);
                    }
                    GUI.DrawTexture(new Rect(iconRect.x + 6, iconRect.y + 6, 24, 24), EditorGUIUtility.IconContent("Folder Icon").image);
                    break;
                }
                case MenuNodeKind.GestureSet:
                    GUI.DrawTexture(new Rect(iconRect.x + 6, iconRect.y + 6, 24, 24), EditorGUIUtility.IconContent("AnimatorController Icon").image);
                    break;
                case MenuNodeKind.Expression:
                    var thumbnail = ExpressionThumbnail(expression);
                    if (thumbnail != null) GUI.DrawTexture(iconRect, thumbnail, ScaleMode.ScaleToFit);
                    break;
            }

            var buttonsWidth = 26 * 4;
            var textRect = new Rect(iconRect.xMax + 6, rect.y + 4, rect.xMax - iconRect.xMax - buttonsWidth - 12, 18);
            if (node.kind == MenuNodeKind.Folder && selected)
            {
                EditorGUI.BeginChangeCheck();
                var name = EditorGUI.TextField(textRect, node.name);
                if (EditorGUI.EndChangeCheck()) Modify(set, "フォルダ名を変更", () => node.name = name);
            }
            else
            {
                GUI.Label(textRect, ExpressionSetUtility.NodeName(set, node), EditorStyles.boldLabel);
            }
            string kindLabel;
            var duplicated = false;
            switch (node.kind)
            {
                case MenuNodeKind.Folder:
                    kindLabel = $"フォルダ（{ExpressionSetUtility.Children(set, node.id).Count()} 件）" + PageSuffix(node);
                    break;
                case MenuNodeKind.GestureSet:
                    var gestureSet = set.FindGestureSet(node.gestureSetId);
                    var count = gestureSet != null ? ExpressionSetUtility.GestureExpressions(set, gestureSet).Count : 0;
                    kindLabel = $"表情セット（表情選択に {count} 件）";
                    break;
                default:
                    duplicated = expression != null && ExpressionSetUtility.IsInGestureOfMenu(set, expression.id);
                    kindLabel = duplicated ? "固定だけ（ジェスチャーと重複：表情選択に重ねて並びます）" : "固定だけ";
                    break;
            }
            GUI.Label(new Rect(textRect.x, textRect.yMax, textRect.width, 16), kindLabel, duplicated ? WarningMiniLabel : EditorStyles.miniLabel);

            var bx = rect.xMax - buttonsWidth - 4;
            if (ExpressionSetUtility.IsMode(node))
            {
                var star = new GUIContent(isDefault ? "★" : "☆", "何も選んでいないときの状態にする");
                if (GUI.Button(new Rect(bx, rect.y + 10, 24, 20), star) && !isDefault)
                {
                    Modify(set, "既定のモードを変更", () => set.defaultModeId = node.id);
                }
            }
            if (GUI.Button(new Rect(bx + 26, rect.y + 10, 24, 20), "↑")) MoveSibling(set, node, -1);
            if (GUI.Button(new Rect(bx + 52, rect.y + 10, 24, 20), "↓")) MoveSibling(set, node, 1);
            if (GUI.Button(new Rect(bx + 78, rect.y + 10, 24, 20), new GUIContent("×", "メニューから外す")))
            {
                var message = node.kind == MenuNodeKind.Folder
                    ? $"フォルダ「{node.name}」と中の項目をメニューから外しますか？（表情や表情セットそのものは消えません）"
                    : $"「{ExpressionSetUtility.NodeName(set, node)}」をメニューから外しますか？（表情や表情セットそのものは消えません）";
                if (EditorUtility.DisplayDialog("メニューから外す", message, "外す", "キャンセル"))
                {
                    Modify(set, "メニューから外す", () => ExpressionSetUtility.RemoveNode(set, node));
                    MarkLibraryDirty();
                    GUIUtility.ExitGUI();
                }
            }

            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                _selectedNodeId = node.id;
                if (node.kind == MenuNodeKind.GestureSet) _gestureNodeId = node.id;
                if (expression != null) Select(SelectionKind.Expression, expression.id, null);
                GUI.FocusControl(null);
                Repaint();
            }
        }

        /// <summary>
        /// メニューに置いていない表情セット（取り込んだが使っていないものなど）。
        /// </summary>
        private void DrawGestureSetsOutsideMenu(ExpressionSet set)
        {
            var outside = set.gestureSets
                .Where(s => !set.menu.Any(n => n.kind == MenuNodeKind.GestureSet && n.gestureSetId == s.id))
                .ToList();
            if (outside.Count == 0) return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("メニューに無い表情セット", EditorStyles.boldLabel);
            foreach (var gestureSet in outside)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(gestureSet.name);
                    if (GUILayout.Button("メニューに追加", GUILayout.Width(100)))
                    {
                        Modify(set, "表情セットをメニューに追加", () => ExpressionSetUtility.MoveNode(set,
                            new MenuNode { kind = MenuNodeKind.GestureSet, gestureSetId = gestureSet.id }, "", null));
                    }
                    if (GUILayout.Button("削除", GUILayout.Width(44)) &&
                        EditorUtility.DisplayDialog("表情セットを削除", $"表情セット「{gestureSet.name}」を削除しますか？", "削除", "キャンセル"))
                    {
                        Modify(set, "表情セットを削除", () => set.gestureSets.Remove(gestureSet));
                        GUIUtility.ExitGUI();
                    }
                }
            }
        }

        private void MoveSibling(ExpressionSet set, MenuNode node, int delta)
        {
            var siblings = ExpressionSetUtility.Children(set, node.parentId).ToList();
            var index = siblings.IndexOf(node);
            var target = index + delta;
            if (target < 0 || target >= siblings.Count) return;

            // 下へ動かすときは、1つ下の項目のさらに次の前に入れる。
            var before = delta < 0 ? siblings[target] : target + 1 < siblings.Count ? siblings[target + 1] : null;
            Modify(set, "メニューを並べ替え", () => ExpressionSetUtility.MoveNode(set, node, node.parentId, before));
        }

        private void HandleMenuDrag(Rect rect, MenuNode node, AnimationClip clip)
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                _menuDragCandidate = node.id;
            }
            else if (e.type == EventType.MouseDrag && _menuDragCandidate == node.id && rect.Contains(e.mousePosition))
            {
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.SetGenericData(MenuNodeDragKey, node.id);
                // 固定の表情は、ジェスチャーの枠にもそのままドロップできるようにクリップも渡す。
                DragAndDrop.objectReferences = clip != null ? new Object[] { clip } : new Object[0];
                DragAndDrop.StartDrag(node.name ?? clip?.name ?? "");
                _menuDragCandidate = null;
                e.Use();
            }
            else if (e.type == EventType.MouseUp)
            {
                _menuDragCandidate = null;
            }
        }

        /// <summary>
        /// メニューの項目、またはクリップのドロップを受け付ける。target がフォルダならその中に、
        /// それ以外ならその前に入れる。target が null ならメニューの一番下に入れる。
        /// </summary>
        private void HandleMenuDrop(ExpressionSet set, Rect rect, MenuNode target)
        {
            var e = Event.current;
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return;
            if (!rect.Contains(e.mousePosition)) return;

            var draggedId = DragAndDrop.GetGenericData(MenuNodeDragKey) as string;
            var dragged = draggedId != null ? set.menu.Find(n => n.id == draggedId) : null;
            var clip = dragged == null ? DragAndDrop.objectReferences.OfType<AnimationClip>().FirstOrDefault() : null;
            if (dragged == null && clip == null) return;

            DragAndDrop.visualMode = dragged != null ? DragAndDropVisualMode.Move : DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragUpdated)
            {
                e.Use();
                return;
            }

            DragAndDrop.AcceptDrag();
            e.Use();

            var parentId = target == null ? "" : target.kind == MenuNodeKind.Folder ? target.id : target.parentId;
            var before = target == null || target.kind == MenuNodeKind.Folder ? null : target;
            if (dragged != null)
            {
                Modify(set, "メニューの項目を移動", () => ExpressionSetUtility.MoveNode(set, dragged, parentId, before));
            }
            else
            {
                var node = new MenuNode { kind = MenuNodeKind.Expression };
                Modify(set, "メニューに表情を追加", () =>
                {
                    node.expressionId = ExpressionSetUtility.FindOrCreateExpression(set, clip).id;
                    ExpressionSetUtility.MoveNode(set, node, parentId, before);
                });
                _selectedNodeId = node.id;
                MarkLibraryDirty();

                // ジェスチャーに割り当て済みの表情は「表情選択」に自動で並ぶので、二重になることを知らせる（追加はする）。
                if (ExpressionSetUtility.IsInGestureOfMenu(set, node.expressionId))
                {
                    ShowNotification(new GUIContent($"「{clip.name}」はジェスチャーに割り当て済みで、表情選択に重ねて並びます（重複）"), 3);
                }
            }
            GUIUtility.ExitGUI();
        }

        /// <summary>
        /// 切り替え演出の設定欄（有効・無効、挟む表情、挟む時間、戻る時間）。
        /// </summary>
        private void DrawSwitchEffect(ExpressionSet set, SwitchEffect effect, string undoName)
        {
            var ids = set.expressions.Select(e => e.id).ToList();
            var names = set.expressions.Select(e => e.name).ToArray();

            EditorGUI.BeginChangeCheck();
            var enabled = EditorGUILayout.ToggleLeft("切り替え演出を使う", effect.enabled);
            var useCommon = effect.useCommonBlink || (!effect.enabled && string.IsNullOrEmpty(effect.betweenExpressionId));
            var index = ids.IndexOf(effect.betweenExpressionId);
            int nextIndex;
            float hold, fade;
            using (new EditorGUI.DisabledScope(!enabled))
            {
                useCommon = EditorGUILayout.Popup("演出", useCommon ? 0 : 1, new[] { "共通の瞬き", "別の表情を挟む" }) == 0;
                nextIndex = useCommon ? index : EditorGUILayout.Popup("挟む表情", index, names);
                if (useCommon) EditorGUILayout.LabelField("「まばたき」で設定した目閉じを使います。", EditorStyles.wordWrappedMiniLabel);
                hold = EditorGUILayout.Slider(useCommon ? "目を閉じている時間（秒）" : "挟む時間（秒）", effect.holdTime, 0f, 1f);
                fade = EditorGUILayout.Slider("次の表情へ移る時間（秒）", effect.fadeTime, 0f, 1f);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Modify(set, undoName, () =>
                {
                    effect.enabled = enabled;
                    effect.useCommonBlink = useCommon;
                    if (nextIndex >= 0) effect.betweenExpressionId = ids[nextIndex];
                    effect.holdTime = hold;
                    effect.fadeTime = fade;
                });
            }

            if (enabled && !useCommon && index < 0)
            {
                EditorGUILayout.HelpBox("挟む表情を選んでください。選ぶまでは演出なしで切り替わります。", MessageType.Info);
            }
        }

    }
}
