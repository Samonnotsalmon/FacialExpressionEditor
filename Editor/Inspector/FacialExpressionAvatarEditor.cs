using System;
using Tab = Samon.FacialExpressionEditor.Editor.ExpressionEditorWindow.Tab;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace Samon.FacialExpressionEditor.Editor
{
    [CustomEditor(typeof(FacialExpressionAvatar))]
    internal class FacialExpressionAvatarEditor : UnityEditor.Editor
    {

        private int _partsLayerIndex = -1;
        private string _newVariantName;
        private string _newExpressionName = "新しい表情";
        private bool _showNewExpression;
        private bool _showBaseFace = true;
        private bool _showInactiveBaseFace;
        private bool _showExpressions = true;
        private bool _showDetails;

        private bool _showUsage = true;
        private bool _showLip;
        private readonly ExpressionEditorWindow.SetupReport _report = new ExpressionEditorWindow.SetupReport();

        public override void OnInspectorGUI()
        {
            var avatar = (FacialExpressionAvatar)target;
            var root = AvatarSetup.AvatarRootOf(avatar);
            var descriptor = root ? root.GetComponent<VRCAvatarDescriptor>() : null;
            var set = avatar.expressionSet;
            bool placed = ExpressionEditorWindow.IsPlaced(avatar);
            if (root) EditorGUILayout.LabelField((placed ? "配置先　" : "編集用　") + root.name, EditorStyles.boldLabel);

            if (!set)
            {
                EditorGUILayout.HelpBox("表情データが未設定です。", MessageType.Info);
                if (GUILayout.Button("新しく始める", GUILayout.Height(30))) ExpressionEditorWindow.OpenStart(root);
                if (GUILayout.Button("既存の表情データを指定…")) _showDetails = true;
            }
            else
            {
                EditorGUILayout.LabelField("表情データ", set.name);
                using (new EditorGUI.DisabledScope(!descriptor))
                    Jump(avatar, Tab.Menu, "表情エディタを開く", GUILayout.Height(30));
            }
            if (!descriptor)
                EditorGUILayout.HelpBox("アバターの中に配置するか、「表情データ・ベース顔」でDescriptorのあるアバターを指定してください。", MessageType.Warning);
            if (!placed && set)
            {
                EditorGUILayout.HelpBox("Play前の確認はシーン内の配置先で行います。", MessageType.Info);
                ExpressionSetEditor.DrawPlacementButton(set, EditorUtility.IsPersistent(avatar) ? avatar : null);
            }
            if (set && descriptor)
            {
                if (Event.current.type == EventType.Layout) _report.Evaluate(avatar);
                if (_report.Issues.Count > 0)
                {
                    EditorGUILayout.HelpBox($"必須設定が残り {_report.Issues.Count} 件です。ビルドが止まると、ほかの設定も反映されません。", MessageType.Error);
                    foreach (var issue in _report.Issues)
                    {
                        EditorGUILayout.LabelField(issue.message, EditorStyles.wordWrappedLabel);
                        Jump(avatar, issue.tab, ExpressionEditorWindow.TabLabels[(int)issue.tab] + " を確認");
                    }
                }
                else if (placed)
                    EditorGUILayout.HelpBox("FEEの必須設定を確認済みです。Playで動作を確認してください。", MessageType.Info);
                if (_report.WriteDefaultsWarning != null) Jump(avatar, Tab.Home, "ホームでMMDの注意を確認");
                using (new EditorGUILayout.HorizontalScope())
                {
                    Jump(avatar, Tab.Face, "動作設定");
                    Jump(avatar, Tab.Parts, "パーツ");
                }

                _showUsage = EditorGUILayout.Foldout(_showUsage,
                    $"使用状況　使用表情 {_report.AssignedCount} / 登録 {set.expressions.Count}", true, EditorStyles.foldoutHeader);
                if (_showUsage)
                {
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        Usage(avatar, Tab.Menu, $"表情セット {set.gestureSets.Count} 組");
                        Usage(avatar, Tab.Parts, $"{set.parts.Count} 件");
                        Usage(avatar, Tab.Blink, set.UsesExistingBlink && set.blinkAnimation ? set.blinkAnimation.name :
                            set.blinkPose ? "専用の目閉じ" : set.customBlink ? "シェイプキー" : "Descriptor");
                        Usage(avatar, Tab.Eyes, set.manualEyeLook ? "手動操作 ON" : "手動操作 OFF");
                        Usage(avatar, Tab.Mmd, set.mmdConvertFaceToBody ? set.mmdFacePath + " → Body" : "Body変換 OFF");
                    }
                }
            }
            if (set && !avatar.faceVariant)
                EditorGUILayout.HelpBox("ベース顔が未設定です。「表情データ・ベース顔」から作成できます。", MessageType.Info);
            if (root && set && avatar.faceVariant && !set.independentClips && FaceVariantUtility.Mismatched(avatar.faceVariant, root).Count > 0)
                EditorGUILayout.HelpBox("アバターと登録したベース顔に違いがあります。「表情データ・ベース顔」で確認してください。", MessageType.Warning);
            _showDetails = EditorGUILayout.Foldout(_showDetails, "表情データ・ベース顔", true, EditorStyles.foldoutHeader);
            if (_showDetails) DrawDetails(avatar);

            var state = LipSyncProfileUtility.Resolve(avatar)?.enabled == true ? "ON" : "OFF";
            var draft = LipSyncProfileUtility.DraftStatus(avatar);
            if (draft != "") EditorGUILayout.HelpBox("リップシンク　" + draft, MessageType.Warning);
            _showLip = EditorGUILayout.Foldout(_showLip, "リップシンク切り替え　" + state, true, EditorStyles.foldoutHeader);
            if (_showLip) LipSyncSettingsGUI.Draw(avatar, root);
        }

        private static void Jump(FacialExpressionAvatar avatar, Tab tab, string label, params GUILayoutOption[] options)
        {
            if (GUILayout.Button(label, options)) ExpressionEditorWindow.OpenPage(avatar, tab);
        }

        private void Usage(FacialExpressionAvatar avatar, Tab tab, string status)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Jump(avatar, tab, ExpressionEditorWindow.TabLabels[(int)tab], GUILayout.Width(92));
                EditorGUILayout.LabelField(_report.Issues.Any(i => i.tab == tab) ? "要設定" : status, EditorStyles.wordWrappedLabel);
            }
        }

        private void DrawDetails(FacialExpressionAvatar avatar)
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(FacialExpressionAvatar.expressionSet)),
                new GUIContent("表情データ"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(FacialExpressionAvatar.faceVariant)),
                new GUIContent("ベース顔"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(FacialExpressionAvatar.sourceAvatar)),
                new GUIContent("編集に使うアバター", "表情エディタで、プレビューと元FXの読み取りに使うアバター（プレハブ）。アバターの中に入れたときは、入れた先のアバターを使います。"));
            if (serializedObject.ApplyModifiedProperties()) GUIUtility.ExitGUI();

            // アバターの中にあればそのアバター、無ければ編集に使うアバター。
            var root = AvatarSetup.AvatarRootOf(avatar);
            var descriptor = root != null ? root.GetComponent<VRCAvatarDescriptor>() : null;
            var set = avatar.expressionSet;

            EditorGUILayout.Space();
            if (set == null)
            {
                EditorGUILayout.HelpBox("表情データがありません。表情エディタの「新しく始める」で作れます。", MessageType.Info);
                if (GUILayout.Button("表情エディタで始める", GUILayout.Height(28))) ExpressionEditorWindow.OpenStart(root);
                return;
            }

            if (descriptor == null)
            {
                EditorGUILayout.HelpBox("この表情設定をアバターの中に入れると、ビルド時に表情が付きます。" +
                                        "ここで編集するには、アバターの中に入れるか「編集に使うアバター」を指定してください。", MessageType.Info);
                return;
            }

            Jump(avatar, Tab.Setup, "基本設定・元FXを開く");
            if (GUILayout.Button("複製してこのアバター専用にする…"))
            {
                DuplicateSet(avatar, set);
                GUIUtility.ExitGUI();
            }
            DrawExpressionSet(set);
            DrawNewExpression(avatar, root, set);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("ベース顔", EditorStyles.boldLabel);
            if (avatar.faceVariant == null)
            {
                DrawCreateVariant(avatar, root, set);
            }
            else if (!set.independentClips)
            {
                DrawVariant(root, set, avatar.faceVariant);
            }
            else
            {
                EditorGUILayout.LabelField($"{avatar.faceVariant.baseFace.Count(k => k.enabled)} 項目を保存しています。更新・補正の除外はエディタの「アバター設定」で行います。", EditorStyles.wordWrappedMiniLabel);
            }
        }

        private static void DrawExpressionSet(ExpressionSet set)
        {
            var replaced = set.originalGestureLayers.Concat(set.originalPartLayers).ToList();
            EditorGUILayout.LabelField("置き換える元FXレイヤー", replaced.Count > 0 ? string.Join(", ", replaced) : "（なし）");

            EditorGUILayout.LabelField("表情の取り込みはエディタ左側のクリップ／フォルダ指定から行います。", EditorStyles.wordWrappedMiniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("表情データを編集"))
                {
                    Selection.activeObject = set;
                }
            }
        }

        private void DrawNewExpression(FacialExpressionAvatar avatar, GameObject root, ExpressionSet set)
        {
            _showNewExpression = EditorGUILayout.Foldout(_showNewExpression, "新しい表情を作成", true);
            if (!_showNewExpression) return;

            EditorGUI.indentLevel++;
            _newExpressionName = EditorGUILayout.TextField("名前", _newExpressionName);
            EditorGUILayout.LabelField("登録したベース顔から表情を作成します。", EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.LabelField($"保存先：{AssetPathUtility.SetupFolder(set)}/Expressions/", EditorStyles.miniLabel);
            EditorGUI.indentLevel--;

            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(_newExpressionName)))
            {
                if (GUILayout.Button("ベース顔から作成"))
                {
                    var expression = ExpressionSetUtility.CreateExpression(set, _newExpressionName.Trim(),
                        ExpressionSetUtility.NewExpressionSource.CurrentFace, null, root, avatar.faceVariant);
                    // 作った表情は、そのまま表情の編集ウィンドウで編集できるようにする。
                    if (expression != null) ExpressionClipEditorWindow.Open(avatar, expression);
                    GUIUtility.ExitGUI();
                }
            }
            if (GUILayout.Button("クリップを合成して作成…")) ExpressionComposerWindow.Open(set, null, e => ExpressionClipEditorWindow.Open(avatar, e));
        }

        private void DrawCreateVariant(FacialExpressionAvatar avatar, GameObject root, ExpressionSet set)
        {
            EditorGUILayout.HelpBox(
                "ベース顔を変えたアバターでは、顔バリアントを作ると、ベース顔をすべての表情に適用できます（表情ごとの調整は表情の編集ウィンドウで）。" +
                "同じ顔の別のアバターは、作った顔バリアントを指定するだけで共有できます。", MessageType.None);

            if (_newVariantName == null) _newVariantName = root.name;
            _newVariantName = EditorGUILayout.TextField("名前", _newVariantName);

            if (GUILayout.Button("このアバターの顔で顔バリアントを作成", GUILayout.Height(24)))
            {
                var variant = FaceVariantUtility.Create(set, root, _newVariantName);
                Undo.RecordObject(avatar, "顔バリアントを設定");
                avatar.faceVariant = variant;
                EditorUtility.SetDirty(avatar);
            }
        }

        private void DrawVariant(GameObject root, ExpressionSet set, FaceVariant variant)
        {
            var mismatched = FaceVariantUtility.Mismatched(variant, root);
            if (mismatched.Count > 0)
            {
                EditorGUILayout.HelpBox(
                    $"このアバターのベース顔が、顔バリアントを検出したときと {mismatched.Count} 箇所違います" +
                    $"（{string.Join(", ", mismatched.Take(3).Select(k => k.blendShape))}など）。\n" +
                    "別の顔のアバターなら別の顔バリアントを、同じ顔なら「ベース顔を検出し直す」を使ってください。",
                    MessageType.Warning);
            }

            if (GUILayout.Button("ベース顔を検出し直す"))
            {
                var missing = FaceVariantUtility.DetectBaseFace(variant, set, root);
                if (missing.Count > 0)
                {
                    EditorUtility.DisplayDialog("ベース顔の検出",
                        $"元Prefabが見つからないため、次のメッシュは検出できませんでした。\n{string.Join("\n", missing)}", "OK");
                }
            }

            DrawBaseFace(variant);
            DrawExpressions(set, variant);
        }

        private void DrawBaseFace(FaceVariant variant)
        {
            var active = variant.baseFace.Where(k => k.enabled).ToList();
            var inactive = variant.baseFace.Where(k => !k.enabled).ToList();

            _showBaseFace = EditorGUILayout.Foldout(_showBaseFace, $"ベース顔（{active.Count}）", true);
            if (_showBaseFace)
            {
                EditorGUI.indentLevel++;
                if (active.Count == 0) EditorGUILayout.LabelField("（元Prefabとの違いはありません）", EditorStyles.miniLabel);
                foreach (var key in active) BaseFaceRow(variant, key);
                EditorGUI.indentLevel--;
            }

            if (inactive.Count == 0) return;

            EditorGUI.indentLevel++;
            _showInactiveBaseFace = EditorGUILayout.Foldout(_showInactiveBaseFace, $"表情で動かないシェイプキーの違い（{inactive.Count}）", true);
            if (_showInactiveBaseFace)
            {
                foreach (var key in inactive) BaseFaceRow(variant, key);
            }
            EditorGUI.indentLevel--;
        }

        private static void BaseFaceRow(FaceVariant variant, BaseFaceKey key)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var label = $"{key.blendShape}   {key.referenceValue:0.#} → {key.variantValue:0.#}";
                var enabled = EditorGUILayout.ToggleLeft(label, key.enabled);
                if (enabled == key.enabled) return;

                Undo.RecordObject(variant, "ベース顔を変更");
                key.enabled = enabled;
                EditorUtility.SetDirty(variant);
            }
        }

        /// <summary>
        /// 表情ごとの、このバリアント用の差し替え。
        /// </summary>
        private void DrawExpressions(ExpressionSet set, FaceVariant variant)
        {
            _showExpressions = EditorGUILayout.Foldout(_showExpressions,
                $"表情の差し替え（{variant.overrides.Count(o => o.clip != null)} / {set.expressions.Count}）", true);
            if (!_showExpressions) return;

            EditorGUI.indentLevel++;
            foreach (var expression in set.expressions)
            {
                var entry = variant.FindOverride(expression.id);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(expression.name, GUILayout.Width(EditorGUIUtility.labelWidth));

                    if (entry == null)
                    {
                        using (new EditorGUI.DisabledScope(true))
                        {
                            EditorGUILayout.ObjectField(expression.clip, typeof(AnimationClip), false);
                        }
                        using (new EditorGUI.DisabledScope(expression.clip == null))
                        {
                            if (GUILayout.Button("複製して差し替え", GUILayout.Width(110)))
                            {
                                FaceVariantUtility.DuplicateForVariant(variant, expression);
                                GUIUtility.ExitGUI();
                            }
                        }
                    }
                    else
                    {
                        var clip = (AnimationClip)EditorGUILayout.ObjectField(entry.clip, typeof(AnimationClip), false);
                        if (clip != entry.clip && clip != null)
                        {
                            Undo.RecordObject(variant, "表情を差し替え");
                            entry.clip = clip;
                            EditorUtility.SetDirty(variant);
                        }
                        if (GUILayout.Button("共有に戻す", GUILayout.Width(110)))
                        {
                            FaceVariantUtility.RevertOverride(variant, expression.id);
                            GUIUtility.ExitGUI();
                        }
                    }
                }

                if (entry != null && FaceVariantUtility.IsSourceUpdated(entry, expression))
                {
                    EditorGUILayout.HelpBox("複製した後に、共有の表情が更新されています。", MessageType.Info);
                }
            }
            EditorGUI.indentLevel--;
        }


        private void DrawPartsImport(VRCAvatarDescriptor descriptor, ExpressionSet set, string[] layerNames)
        {
            var candidates = layerNames.Where(n => !set.originalGestureLayers.Contains(n)).ToArray();
            if (candidates.Length == 0) return;

            if (_partsLayerIndex < 0 || _partsLayerIndex >= candidates.Length)
            {
                _partsLayerIndex = Math.Max(0, Array.FindIndex(candidates,
                    n => n.IndexOf("part", StringComparison.OrdinalIgnoreCase) >= 0));
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                _partsLayerIndex = EditorGUILayout.Popup("パーツの取り込み元", _partsLayerIndex, candidates);
                if (GUILayout.Button("取り込む", GUILayout.Width(80)))
                {
                    var added = FxImporter.ImportPartsFromLayer(descriptor, set, candidates[_partsLayerIndex]);
                    EditorUtility.DisplayDialog("パーツの取り込み", $"パーツを {added} 件追加しました。", "OK");
                }
            }
        }

        private static void DuplicateSet(FacialExpressionAvatar avatar, ExpressionSet set)
        {
            DedicatedSetupWindow.Open(avatar);
        }
    }
}
