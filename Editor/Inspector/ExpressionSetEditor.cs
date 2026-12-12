using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Samon.FacialExpressionEditor.Editor
{
    [CustomEditor(typeof(ExpressionSet))]
    internal class ExpressionSetEditor : UnityEditor.Editor
    {
        private bool _showExpressions;
        private bool _showParts;
        private bool _showAdvanced;
        private readonly HashSet<string> _openPartProperties = new HashSet<string>();

        public override void OnInspectorGUI()
        {
            var set = (ExpressionSet)target;

            EditorGUILayout.HelpBox("表情データを選択中です。Play前の確認はシーン内の配置先で行います。", MessageType.Info);
            DrawPlacementButton(set);
            EditorGUILayout.LabelField("登録表情", $"{set.expressions.Count} 件");
            EditorGUILayout.LabelField("表情セット", $"{set.gestureSets.Count} 組");
            EditorGUILayout.LabelField("パーツ", $"{set.parts.Count} 件");
            if (GUILayout.Button("このデータで割り当てを開く", GUILayout.Height(28)))
            {
                var setups = AvatarSetup.FindSetups().Where(s => s.expressionSet == set && AvatarSetup.AvatarRootOf(s))
                    .OrderByDescending(ExpressionEditorWindow.IsPlaced).ToArray();
                ChooseSetup(setups, a => ExpressionEditorWindow.OpenPage(a, ExpressionEditorWindow.Tab.Menu));
            }
            EditorGUILayout.LabelField("変更はこのデータを使うすべての設定に反映されます。", EditorStyles.wordWrappedMiniLabel);
            Undo.RecordObject(set, "表情セットを編集");
            EditorGUI.BeginChangeCheck();
            set.defaultTransitionDuration = EditorGUILayout.FloatField("遷移時間（秒）", set.defaultTransitionDuration);

            EditorGUILayout.HelpBox("表情メニュー・表情セット（ジェスチャー）・固定の表情は、表情エディタで編集します。", MessageType.None);
            EditorGUILayout.Space();
            DrawParts(set);
            EditorGUILayout.Space();
            DrawExpressions(set);
            EditorGUILayout.Space();
            DrawAdvanced(set);

            if (EditorGUI.EndChangeCheck())
            {
                EditorUtility.SetDirty(set);
            }
        }




        internal static void DrawPlacementButton(ExpressionSet set, FacialExpressionAvatar prefab = null)
        {
            if (!GUILayout.Button("シーンの配置先を選択")) return;
            var matches = Object.FindObjectsByType<FacialExpressionAvatar>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(a => a.expressionSet == set && ExpressionEditorWindow.IsPlaced(a))
                .Where(a => !prefab || PrefabUtility.GetCorrespondingObjectFromSource(a) == prefab).ToArray();
            ChooseSetup(matches, a => Selection.activeGameObject = a.gameObject);
        }

        private static void ChooseSetup(FacialExpressionAvatar[] setups, System.Action<FacialExpressionAvatar> select)
        {
            if (setups.Length == 0)
            {
                EditorUtility.DisplayDialog("表情データ", "該当する設定がありません。このデータを使う設定用Prefabをシーンのアバターに配置してください。", "閉じる");
                return;
            }
            if (setups.Length == 1) { select(setups[0]); return; }
            var menu = new GenericMenu();
            int index = 0;
            foreach (var setup in setups)
            {
                var label = (++index) + ". " + AvatarSetup.DisplayName(setup) + "　" + setup.name;
                menu.AddItem(new GUIContent(label), false, () => select(setup));
            }
            menu.ShowAsContext();
        }

        private void DrawParts(ExpressionSet set)
        {
            _showParts = EditorGUILayout.Foldout(_showParts, $"パーツ（{set.parts.Count}）", true, EditorStyles.foldoutHeader);
            if (!_showParts) return;

            EditorGUILayout.HelpBox(
                "ゲーム中にメニューから表情へ重ねて出せます。同じ「排他グループ」のパーツは同時に出ません。", MessageType.None);

            foreach (var part in set.parts.ToList())
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var name = EditorGUILayout.DelayedTextField(part.name);
                        if (name != part.name)
                        {
                            var error = ExpressionSetUtility.RenamePart(set, part, name);
                            if (!string.IsNullOrEmpty(error)) EditorUtility.DisplayDialog("名前を変更できません", error, "OK");
                        }
                        if (GUILayout.Button("削除", GUILayout.Width(44)))
                        {
                            set.parts.Remove(part);
                            EditorUtility.SetDirty(set);
                            GUIUtility.ExitGUI();
                        }
                    }

                    var clip = (AnimationClip)EditorGUILayout.ObjectField("クリップ", part.clip, typeof(AnimationClip), false);
                    if (clip != part.clip)
                    {
                        part.clip = clip;
                        part.originalClip = ExpressionSetUtility.FindExpressionByClip(set, clip)?.originalClip ?? clip;
                        part.properties = FxImporter.DefaultPartProperties(clip);
                    }

                    part.exclusiveGroup = EditorGUILayout.TextField("排他グループ", part.exclusiveGroup);
                    var groups = set.exclusiveGroups.Concat(set.parts.Select(p => p.exclusiveGroup)).Where(g => !string.IsNullOrWhiteSpace(g)).Distinct().OrderBy(g => g).ToList();
                    var selectedGroup = EditorGUILayout.Popup("登録済みから選ぶ", groups.IndexOf(part.exclusiveGroup) + 1, new[] { "なし" }.Concat(groups).ToArray());
                    part.exclusiveGroup = selectedGroup == 0 ? "" : groups[selectedGroup - 1];
                    foreach (var group in groups) if (!set.exclusiveGroups.Contains(group)) set.exclusiveGroups.Add(group);
                    DrawPartProperties(part);
                }
            }

            var dropped = (AnimationClip)EditorGUILayout.ObjectField("クリップを追加", null, typeof(AnimationClip), false);
            if (dropped != null)
            {
                set.parts.Add(new FacialPart
                {
                    name = dropped.name,
                    clip = dropped,
                    properties = FxImporter.DefaultPartProperties(dropped),
                });
            }
        }

        private void DrawPartProperties(FacialPart part)
        {
            if (part.clip == null) return;

            var floatBindings = AnimationUtility.GetCurveBindings(part.clip);
            var objectBindings = AnimationUtility.GetObjectReferenceCurveBindings(part.clip);
            var total = floatBindings.Length + objectBindings.Length;

            var open = _openPartProperties.Contains(part.id);
            var next = EditorGUILayout.Foldout(open, $"動かすプロパティ（{part.properties.Count} / {total}）", true);
            if (next != open)
            {
                if (next) _openPartProperties.Add(part.id);
                else _openPartProperties.Remove(part.id);
            }
            if (!next) return;

            EditorGUI.indentLevel++;
            foreach (var binding in floatBindings)
            {
                var curve = AnimationUtility.GetEditorCurve(part.clip, binding);
                var value = curve != null && curve.keys.Length > 0 ? curve.keys.Max(k => k.value) : 0;
                PropertyToggle(part, binding, $"{ShortName(binding)}  ({value:0.##})");
            }
            foreach (var binding in objectBindings)
            {
                PropertyToggle(part, binding, ShortName(binding));
            }
            EditorGUI.indentLevel--;
        }

        private static void PropertyToggle(FacialPart part, EditorCurveBinding binding, string label)
        {
            var key = ExpressionClipBuilder.Key(binding);
            var on = part.properties.Contains(key);
            var next = EditorGUILayout.ToggleLeft(label, on);
            if (next && !on) part.properties.Add(key);
            if (!next && on) part.properties.Remove(key);
        }

        private static string ShortName(EditorCurveBinding binding)
        {
            var property = binding.propertyName.StartsWith("blendShape.")
                ? binding.propertyName.Substring("blendShape.".Length)
                : $"{binding.type.Name}.{binding.propertyName}";
            return string.IsNullOrEmpty(binding.path) ? property : $"{binding.path} / {property}";
        }

        private void DrawExpressions(ExpressionSet set)
        {
            _showExpressions = EditorGUILayout.Foldout(_showExpressions, $"表情（{set.expressions.Count}）", true, EditorStyles.foldoutHeader);
            if (!_showExpressions) return;

            foreach (var expression in set.expressions.ToList())
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var name = EditorGUILayout.DelayedTextField(expression.name);
                        if (name != expression.name)
                        {
                            var error = ExpressionSetUtility.RenameExpression(set, expression, name);
                            if (!string.IsNullOrEmpty(error)) EditorUtility.DisplayDialog("名前を変更できません", error, "OK");
                        }
                        if (GUILayout.Button("削除", GUILayout.Width(44)))
                        {
                            RemoveExpression(set, expression);
                            GUIUtility.ExitGUI();
                        }
                    }

                    expression.clip = (AnimationClip)EditorGUILayout.ObjectField("クリップ", expression.clip, typeof(AnimationClip), false);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        expression.overrideTransitionDuration = EditorGUILayout.ToggleLeft("遷移時間を個別に設定",
                            expression.overrideTransitionDuration, GUILayout.Width(EditorGUIUtility.labelWidth));
                        using (new EditorGUI.DisabledScope(!expression.overrideTransitionDuration))
                        {
                            expression.transitionDuration = EditorGUILayout.FloatField(
                                expression.overrideTransitionDuration ? expression.transitionDuration : set.defaultTransitionDuration);
                        }
                    }
                }
            }

            var dropped = (AnimationClip)EditorGUILayout.ObjectField("クリップから追加", null, typeof(AnimationClip), false);
            if (dropped != null)
            {
                set.expressions.Add(new Expression { name = dropped.name, clip = dropped });
            }

            if (GUILayout.Button("表情を追加"))
            {
                set.expressions.Add(new Expression { name = "新しい表情" });
            }
        }

        private void DrawAdvanced(ExpressionSet set)
        {
            _showAdvanced = EditorGUILayout.Foldout(_showAdvanced, "詳細", true, EditorStyles.foldoutHeader);
            if (!_showAdvanced) return;

            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(ExpressionSet.originalGestureLayers)),
                new GUIContent("置き換える元FXレイヤー（ジェスチャー）"), true);
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(ExpressionSet.originalPartLayers)),
                new GUIContent("置き換える元FXレイヤー（パーツ）"), true);
            if (serializedObject.ApplyModifiedProperties())
            {
                FxLayerSelection.SyncImportSelection(set);
                EditorUtility.SetDirty(set);
            }

            EditorGUILayout.LabelField("ライブラリのフォルダ", EditorStyles.miniBoldLabel);
            foreach (var guid in set.libraryFolderGuids.ToList())
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    EditorGUILayout.LabelField(string.IsNullOrEmpty(path) ? "（見つかりません）" : path);
                    if (GUILayout.Button("削除", GUILayout.Width(44)))
                    {
                        set.libraryFolderGuids.Remove(guid);
                        EditorUtility.SetDirty(set);
                        GUIUtility.ExitGUI();
                    }
                }
            }

            var folder = EditorGUILayout.ObjectField("フォルダを追加", null, typeof(DefaultAsset), false);
            if (folder != null && AssetDatabase.IsValidFolder(AssetDatabase.GetAssetPath(folder)))
            {
                FxImporter.AddFolder(set, folder);
            }
        }

        private static (string[] ids, string[] labels) ExpressionOptions(ExpressionSet set)
        {
            var ids = new[] { "" }.Concat(set.expressions.Select(e => e.id)).ToArray();
            var labels = new[] { "（なし）" }
                .Concat(set.expressions.Select((e, i) => $"{i + 1}. {(string.IsNullOrEmpty(e.name) ? "（名前なし）" : e.name)}"))
                .ToArray();
            return (ids, labels);
        }

        private static string ExpressionPopup(string current, string[] ids, string[] labels)
        {
            var index = System.Array.IndexOf(ids, current ?? "");
            if (index < 0) index = 0;
            var next = EditorGUILayout.Popup(index, labels);
            return next == 0 ? null : ids[next];
        }

        private static void RemoveExpression(ExpressionSet set, Expression expression)
        {
            ExpressionSetUtility.RemoveExpression(set, expression);
            EditorUtility.SetDirty(set);
        }
    }
}
