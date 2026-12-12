using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Samon.FacialExpressionEditor.Editor
{
    internal partial class ExpressionEditorWindow
    {
        private void DrawManualEyeLook(ExpressionSet set)
        {
            EditorGUILayout.Space(12);
            var enabled = EditorGUILayout.ToggleLeft("視線操作メニューを追加", set.manualEyeLook);
            if (enabled != set.manualEyeLook) Modify(set, "視線操作メニュー", () => set.manualEyeLook = enabled);
            if (!enabled) return;
            EditorGUILayout.HelpBox("ONの間は手動の目線を優先し、OFFで元の視線制御へ戻ります。各クリップの先頭の姿勢を使います。", MessageType.Info);
            var mode = (EyeLookSetupMode)EditorGUILayout.Popup("設定方法", (int)set.eyeLookSetupMode,
                new[] { "クリップを割り当てる", "Eye Lookから生成する", "シェイプキーから生成する" });
            if (mode != set.eyeLookSetupMode)
            {
                ResetEyeShapeSearch();
                Modify(set, "視線の設定方法を変更", () => set.eyeLookSetupMode = mode);
            }
            var generate = mode != EyeLookSetupMode.AssignClips;
            if (generate)
            {
                var shapes = mode == EyeLookSetupMode.GenerateFromBlendShapes;
                string error = null;
                if (shapes)
                {
                    DrawEyeShapeFields(set);
                    error = EyeLookPoseUtility.ShapeError(set, AvatarRoot);
                    if (error != null) EditorGUILayout.HelpBox(error, MessageType.Info);
                }
                else EditorGUILayout.LabelField("Avatar Descriptorの目のボーンと5方向の回転設定から生成します。", EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUI.DisabledScope(error != null || _eyeWindow))
                if (GUILayout.Button(shapes ? "シェイプキーから5方向のクリップを生成・割り当て" : "Avatar DescriptorのEye Lookから生成"))
                {
                    try { EyeLookPoseUtility.Generate(set, Descriptor); ShowEyeDirection(0); }
                    catch (InvalidOperationException e) { EditorUtility.DisplayDialog("視線クリップを生成", e.Message, "OK"); }
                }
                EditorGUILayout.LabelField("生成するまで使用中のクリップは変わりません。以前のファイルは残ります。", EditorStyles.wordWrappedMiniLabel);
            }
            else EditorGUILayout.LabelField("視線だけを記録した正面・上下左右のクリップを指定してください。", EditorStyles.wordWrappedMiniLabel);
            for (var i = 0; i < ManualEyeLook.Labels.Length; i++)
            using (new EditorGUILayout.HorizontalScope())
            {
                var old = EyeClip(set, i);
                using (new EditorGUI.DisabledScope(generate))
                {
                    var clip = (AnimationClip)EditorGUILayout.ObjectField(ManualEyeLook.Labels[i], old, typeof(AnimationClip), false);
                    if (clip != old)
                    {
                        var index = i;
                        Modify(set, "視線クリップを変更", () => { Array.Resize(ref set.eyeLookPoses, 5); set.eyeLookPoses[index] = clip; });
                        if (clip) ShowEyeDirection(index);
                    }
                }
                using (new EditorGUI.DisabledScope(!old))
                    if (GUILayout.Button(_eyeDirection == i && ShowDetail && (!EditingEyeShapes(set) || _showSavedEye) ? "表示中" : "プレビュー", GUILayout.Width(88)))
                    {
                        ShowEyeDirection(i);
                        _showSavedEye = true;
                    }
            }
            try { ManualEyeLook.Validate(set); }
            catch (InvalidOperationException e) { EditorGUILayout.HelpBox(e.Message, MessageType.Warning); }
        }

        private string _eyeShapeSearch = "";
        private string _eyeTrialName;
        private float _eyeTrialWeight;
        private bool _showSavedEye;

        private void ResetEyeShapeSearch()
        {
            if (_eyeWindow) _eyeWindow.Close();
            _eyeShapeSearch = "";
            _eyeTrialName = null;
            _showSavedEye = false;
        }

        private static bool EditingEyeShapes(ExpressionSet set) =>
            set.eyeLookSetupMode == EyeLookSetupMode.GenerateFromBlendShapes && !string.IsNullOrEmpty(set.eyeLookMeshPath);

        private void FillEyeShapePreview(ExpressionSet set, AnimationClip clip)
        {
            var mesh = AvatarRoot.transform.Find(set.eyeLookMeshPath)?.GetComponent<SkinnedMeshRenderer>()?.sharedMesh;
            if (!mesh) { _taskLabel = "メッシュを選び直してください"; return; }
            var trial = _eyeTrialName != null;
            _taskLabel = trial ? $"試し表示　{_eyeTrialName}  {_eyeTrialWeight:0.#}" :
                "編集中　" + ManualEyeLook.Labels[_eyeDirection];
            void Write(string name, float value)
            {
                if (!string.IsNullOrEmpty(name) && mesh.GetBlendShapeIndex(name) >= 0)
                    AnimationUtility.SetEditorCurve(clip, ClipEditing.BlendShape(set.eyeLookMeshPath, name),
                        AnimationCurve.Constant(0, 1, value));
            }
            for (var i = 0; i < 4; i++)
                Write(set.eyeLookShapes[i], !trial && _eyeDirection == i + 1 ? set.eyeLookWeights[i] : 0);
            if (trial) Write(_eyeTrialName, _eyeTrialWeight);
        }

        private void DrawEyeShapeFields(ExpressionSet set)
        {
            var root = AvatarRoot;
            if (!root) return;
            var paths = root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(r => r.transform != root.transform && r.sharedMesh && r.sharedMesh.blendShapeCount > 0)
                .Select(r => AnimationUtility.CalculateTransformPath(r.transform, root.transform)).ToArray();
            var current = Array.IndexOf(paths, set.eyeLookMeshPath);
            var selected = EditorGUILayout.Popup("対象メッシュ", current + 1,
                new[] { "未選択" }.Concat(paths).ToArray()) - 1;
            if (selected != current)
                Modify(set, "視線メッシュを変更", () =>
                {
                    ResetEyeShapeSearch();
                    set.eyeLookMeshPath = selected < 0 ? "" : paths[selected];
                    set.eyeLookShapes = new string[4];
                });
            if (selected < 0) return;
            var mesh = root.transform.Find(paths[selected])?.GetComponent<SkinnedMeshRenderer>()?.sharedMesh;
            if (!mesh) return;
            EditorGUILayout.LabelField("編集する方向を選び、別ウィンドウでシェイプキーと強度を設定します。", EditorStyles.wordWrappedMiniLabel);
            for (var i = 0; i < 4; i++)
            using (new EditorGUILayout.HorizontalScope())
            {
                var index = i;
                var name = set.eyeLookShapes[i];
                if (GUILayout.Button(ManualEyeLook.Labels[i + 1] + " を編集", GUILayout.Width(80)))
                    OpenEyeShapeWindow(set, mesh, i);
                GUILayout.Label(string.IsNullOrEmpty(name) ? "未設定" : $"{name}  ({set.eyeLookWeights[i]:0.#})",
                    GUILayout.ExpandWidth(true));
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(name)))
                    if (GUILayout.Button("解除", GUILayout.Width(44)))
                    {
                        if (_eyeWindow) _eyeWindow.Close();
                        Modify(set, "視線の割り当てを解除", () => set.eyeLookShapes[index] = "");
                        ShowEyeDirection(0);
                    }
            }
        }

        [NonSerialized] private EyeShapeWindow _eyeWindow;

        private void OpenEyeShapeWindow(ExpressionSet set, Mesh mesh, int index)
        {
            if (_eyeWindow) _eyeWindow.Close();
            var avatar = _avatar;
            var path = set.eyeLookMeshPath;
            var window = _eyeWindow = CreateInstance<EyeShapeWindow>();
            bool Valid() => this && _eyeWindow == window && !_starting && _tab == Tab.Eyes &&
                avatar && avatar == _avatar && set && avatar.expressionSet == set && set.manualEyeLook &&
                EditingEyeShapes(set) && set.eyeLookMeshPath == path && mesh && AvatarRoot &&
                AvatarRoot.transform.Find(path)?.GetComponent<SkinnedMeshRenderer>()?.sharedMesh == mesh;
            window.IsValid = Valid;
            window.Preview = (name, weight) =>
            {
                _eyeDirection = index + 1;
                _eyeTrialName = name;
                _eyeTrialWeight = weight;
                _showSavedEye = false;
                RestartTaskPreview();
            };
            window.Commit = (name, weight) =>
            {
                if (!Valid()) return;
                Modify(set, "視線シェイプキーを割り当て", () =>
                {
                    set.eyeLookShapes[index] = name;
                    set.eyeLookWeights[index] = weight;
                });
            };
            window.Closed = search =>
            {
                if (!this || _eyeWindow != window) return;
                var valid = Valid();
                _eyeWindow = null;
                _eyeShapeSearch = search;
                _eyeTrialName = null;
                if (valid) ShowEyeDirection(index + 1);
                else { InvalidateDetailPreview(); Repaint(); }
            };
            ShowEyeDirection(index + 1);
            window.Open(set, mesh, index, _eyeShapeSearch, position);
        }
    }
}
