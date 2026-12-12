using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Samon.FacialExpressionEditor.Editor
{
    internal partial class ExpressionEditorWindow
    {
        [SerializeField] private bool _hideDetail;
        private bool _canPreview;
        private bool ShowDetail { get; set; }
        private bool IsTaskPreview => _tab != Tab.Menu && _tab != Tab.Parts && _tab != Tab.Face &&
            !(_tab == Tab.Setup && _selectionKind == SelectionKind.OriginalClip && _selectedClip);
        private int _eyeDirection;
        private AnimationClip _motionPreview;
        private bool _applyCancel = true;
        private string _mouthExpression;
        private LipSyncTarget _lipTarget;
        private string _viseme;
        private int _visemeIndex;
        private string _taskLabel;

        private void ResetPreviewTargets()
        {
            _eyeDirection = 0;
            ResetEyeShapeSearch();
            _motionPreview = null;
            _lipTarget = null;
            _viseme = null;
            _visemeIndex = 0;
            _mouthExpression = null;
            _applyCancel = true;
        }

        private static AnimationClip EyeClip(ExpressionSet set, int i) =>
            set.eyeLookPoses != null && i >= 0 && i < set.eyeLookPoses.Length ? set.eyeLookPoses[i] : null;

        private void ShowEyeDirection(int i)
        {
            _eyeTrialName = null;
            _showSavedEye = false;
            _eyeDirection = i;
            RestartTaskPreview();
        }

        private void RestartTaskPreview()
        {
            _hideDetail = false;
            InvalidateDetailPreview();
            Repaint();
        }

        // Keep the same column count throughout a Layout / Repaint pair.
        private void UpdatePreviewTarget(ExpressionSet set)
        {
            _canPreview = true;
            switch (_tab)
            {
                case Tab.Home:
                case Tab.Mmd:
                    _canPreview = false;
                    break;
                case Tab.Eyes:
                    if (EditingEyeShapes(set))
                    {
                        if (_eyeDirection < 0 || _eyeDirection > 4) _eyeDirection = 0;
                        _canPreview = set.manualEyeLook;
                        break;
                    }
                    if (!EyeClip(set, _eyeDirection))
                        _eyeDirection = set.eyeLookPoses == null ? -1 : System.Array.FindIndex(set.eyeLookPoses, clip => clip);
                    _canPreview = set.manualEyeLook && _eyeDirection >= 0 && _eyeDirection < ManualEyeLook.Labels.Length;
                    break;
                case Tab.Blink:
                    _canPreview = FaceControlPlan.BlinkSetupWarning(set, AvatarRoot) == null;
                    break;
                case Tab.Mouth:
                    _canPreview = set.mouthCancelAnimation && MouthMorphsInUse(set).Count > 0;
                    break;
                case Tab.Lip:
                    _canPreview = _avatar.lipSyncSwitch?.enabled == true && _lipTarget != null &&
                        _avatar.lipSyncSwitch.targets.Contains(_lipTarget) && ValidLipMesh(_lipTarget) && !string.IsNullOrEmpty(_viseme);
                    break;
                case Tab.Afk:
                case Tab.AfkContacts:
                    _canPreview = _motionPreview && MotionChoices(set).Contains(_motionPreview);
                    if (!_canPreview) _motionPreview = null;
                    break;
                case Tab.Face:
                    if (_selectionKind != SelectionKind.Expression ||
                        !ExpressionSetUtility.AssignedExpressions(set).Any(e => e.id == _selectedId))
                        _selectionKind = SelectionKind.None;
                    break;
            }
            ShowDetail = _canPreview && !_hideDetail;
            if (!ShowDetail)
            {
                PreviewRect = Rect.zero;
                if (_detailClipReady) InvalidateDetailPreview();
                ReleaseDetailTexture();
            }
        }

        private AnimationClip[] MotionChoices(ExpressionSet set)
        {
            var clips = set.motionRules.Where(r => IsAfkRule(r) == (_tab == Tab.Afk)).SelectMany(r => r.sourceClips);
            if (_tab == Tab.Afk) clips = FxAnalysis.AfkClips.Concat(clips);
            return clips.Where(c => c).Distinct().ToArray();
        }

        private void DrawMotionPicker(ExpressionSet set)
        {
            var clips = MotionChoices(set);
            if (clips.Length == 0) return;
            var current = System.Array.IndexOf(clips, _motionPreview) + 1;
            var index = EditorGUILayout.Popup("表情プレビュー", current, new[] { "選択なし" }
                .Concat(clips.Select(c => c.name)).ToArray());
            if (index == current) return;
            _motionPreview = index > 0 ? clips[index - 1] : null;
            RestartTaskPreview();
        }

        private bool ValidLipMesh(LipSyncTarget target) =>
            target != null && target.mesh && target.mesh.sharedMesh && target.mesh.transform.IsChildOf(AvatarRoot.transform) &&
            (!target.photoRoot || target.photoRoot.transform.IsChildOf(AvatarRoot.transform));

        private void DrawVisemePicker()
        {
            var config = _avatar.lipSyncSwitch;
            if (config?.enabled != true) return;
            var targets = config.targets.Where(ValidLipMesh).ToList();
            if (targets.Count == 0) return;
            var current = targets.IndexOf(_lipTarget) + 1;
            var index = EditorGUILayout.Popup("口形プレビュー", current, new[] { "選択なし" }
                .Concat(targets.Select(t => t.label)).ToArray());
            if (index != current || (index == 0 && _lipTarget != null))
            {
                _lipTarget = index == 0 ? null : targets[index - 1];
                _visemeIndex = 0;
                _viseme = null;
                RestartTaskPreview();
            }
            if (index <= 0) return;
            var names = LipSyncSetup.ResolveNames(_lipTarget.visemes, _lipTarget.mesh);
            var valid = Enumerable.Range(0, names.Length).Where(i => !string.IsNullOrEmpty(names[i]) &&
                _lipTarget.mesh.sharedMesh.GetBlendShapeIndex(names[i]) >= 0).ToArray();
            if (valid.Length == 0)
            {
                _viseme = null;
                EditorGUILayout.HelpBox("詳細設定で口形を指定してください。", MessageType.Info);
                return;
            }
            var chosen = EditorGUILayout.Popup("口形", Mathf.Clamp(_visemeIndex, 0, valid.Length - 1),
                valid.Select(i => LipSyncSetup.Visemes[i] + " / " + names[i]).ToArray());
            _visemeIndex = chosen;
            if (_viseme != names[valid[chosen]])
            {
                _viseme = names[valid[chosen]];
                RestartTaskPreview();
            }
        }

        private Texture2D RenderLipTarget(int size)
        {
            using (var portrait = new FacePreview(AvatarRoot, Set))
            {
                portrait.ConfigurePortrait(_lipTarget);
                portrait.Apply(_detailClip);
                return portrait.RenderStatic(size);
            }
        }

        private static int Stamp(Object obj) => obj ? EditorUtility.GetDirtyCount(obj) : 0;

        private void PrepareTaskClip(ExpressionSet set)
        {
            var source = _tab == Tab.Eyes ? EyeClip(set, _eyeDirection) :
                _tab == Tab.Blink ? (set.UsesExistingBlink ? set.blinkAnimation : set.blinkPose) :
                _tab == Tab.Mouth ? set.mouthCancelAnimation : _motionPreview;
            var key = $"{_tab}/{Stamp(set)}/{Stamp(Variant)}/{(source ? source.GetInstanceID() : 0)}/{Stamp(source)}";
            if (_tab == Tab.Eyes) key += $"/{_eyeDirection}/{Stamp(EyeClip(set, 0))}";
            if (_tab == Tab.Lip) key += $"/{Stamp(_avatar)}/{_lipTarget?.mesh?.GetInstanceID()}/{_viseme}";
            if (_tab == Tab.Mouth) key += $"/{_applyCancel}/{_mouthExpression}";
            if (_detailClipReady && _detailSelectionKey == key) return;
            InvalidateDetailPreview();
            _detailSelectionKey = key;
            _detailClip = MakeTaskClip(set, source);
            _detailTimeVarying = (_tab == Tab.Blink || _tab == Tab.Afk || _tab == Tab.AfkContacts) &&
                PreviewClips.IsTimeVarying(_detailClip);
            _detailClipReady = true;
        }

        private AnimationClip MakeTaskClip(ExpressionSet set, AnimationClip source)
        {
            _taskLabel = source ? source.name : "";
            if (_tab == Tab.Setup)
            {
                _taskLabel = "ベース顔";
                return PreviewClips.ForBaseFace(set, Variant, AvatarRoot);
            }
            if (source && (_tab == Tab.Afk || (_tab == Tab.AfkContacts &&
                set.motionRules.Any(r => r.enabled && r.applyBaseFace && r.sourceClips.Contains(source)))))
                return PreviewClips.ForAfk(source, Variant, AvatarRoot, set);
            if ((_tab == Tab.AfkContacts || (_tab == Tab.Blink && set.UsesExistingBlink)) && source)
            {
                var copy = Instantiate(source);
                copy.hideFlags = HideFlags.HideAndDontSave;
                return copy;
            }
            if (_tab == Tab.Mouth && source)
            {
                var expression = set.FindExpression(_mouthExpression);
                var face = expression != null ? PreviewClips.ForExpression(expression, Variant, AvatarRoot) :
                    PreviewClips.ForBaseFace(set, Variant, AvatarRoot);
                PreviewClips.Freeze(face, 1);
                if (_applyCancel)
                    foreach (var binding in FaceControlPlan.ResolveMouthShapes(set, AvatarRoot))
                        AnimationUtility.SetEditorCurve(face, binding, AnimationCurve.Constant(0, 1,
                            AnimationUtility.GetEditorCurve(source, binding).Evaluate(0)));
                return face;
            }
            var clip = new AnimationClip { hideFlags = HideFlags.HideAndDontSave };
            if (_tab == Tab.Eyes && EditingEyeShapes(set) && !_showSavedEye)
            {
                FillEyeShapePreview(set, clip);
                return clip;
            }
            if (_tab == Tab.Eyes && source)
            {
                // Match the directional blend tree: missing channels inherit the straight pose.
                var front = EyeClip(set, 0) ? EyeClip(set, 0) : source;
                foreach (var binding in AnimationUtility.GetCurveBindings(front))
                {
                    var curve = AnimationUtility.GetEditorCurve(source, binding) ?? AnimationUtility.GetEditorCurve(front, binding);
                    AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0, 1, curve.Evaluate(0)));
                }
            }
            if (_tab == Tab.Blink)
            {
                _taskLabel = "目閉じ設定から生成";
                foreach (var (binding, closed) in FaceControlPlan.ResolveBlinkShapes(set, AvatarRoot))
                {
                    AnimationUtility.GetFloatValue(AvatarRoot, binding, out var open);
                    AnimationUtility.SetEditorCurve(clip, binding, GenerateFxPass.BlinkCurve(open, closed));
                }
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
            }
            if (_tab == Tab.Lip && ValidLipMesh(_lipTarget) && !string.IsNullOrEmpty(_viseme))
            {
                _taskLabel = _lipTarget.label + " / " + _viseme;
                var path = AnimationUtility.CalculateTransformPath(_lipTarget.mesh.transform, AvatarRoot.transform);
                AnimationUtility.SetEditorCurve(clip, ClipEditing.BlendShape(path, _viseme), AnimationCurve.Constant(0, 1, 100));
            }
            return clip;
        }

        private void DrawTaskControls(ExpressionSet set)
        {
            EditorGUILayout.LabelField(_taskLabel, EditorStyles.wordWrappedLabel);
            if (_tab == Tab.Eyes)
            {
                void Direction(int i)
                {
                    var editing = EditingEyeShapes(set);
                    var active = _eyeDirection == i && (!editing || (!_showSavedEye && _eyeTrialName == null));
                    using (new EditorGUI.DisabledScope(!editing && !EyeClip(set, i)))
                        if (GUILayout.Toggle(active, ManualEyeLook.Labels[i], "Button", GUILayout.Width(60)) && !active)
                            ShowEyeDirection(i);
                }
                using (new EditorGUILayout.HorizontalScope())
                { GUILayout.FlexibleSpace(); Direction(1); GUILayout.FlexibleSpace(); }
                using (new EditorGUILayout.HorizontalScope())
                { GUILayout.FlexibleSpace(); Direction(3); Direction(0); Direction(4); GUILayout.FlexibleSpace(); }
                using (new EditorGUILayout.HorizontalScope())
                { GUILayout.FlexibleSpace(); Direction(2); GUILayout.FlexibleSpace(); }
            }
            if (_tab == Tab.Mouth)
            {
                var expressions = ExpressionSetUtility.AssignedExpressions(set);
                var index = expressions.FindIndex(e => e.id == _mouthExpression) + 1;
                var next = EditorGUILayout.Popup(index, new[] { "ベース顔" }.Concat(expressions.Select(e => e.name)).ToArray());
                if (next != index) _mouthExpression = next == 0 ? null : expressions[next - 1].id;
                _applyCancel = GUILayout.Toolbar(_applyCancel ? 1 : 0, new[] { "適用前", "適用後" }) == 1;
                EditorGUILayout.LabelField("比較用に口キャンセルだけを適用します。", EditorStyles.wordWrappedMiniLabel);
            }
            if (_tab == Tab.Afk || _tab == Tab.AfkContacts)
                EditorGUILayout.LabelField("顔の変化のみ表示します。全身の動作はPlayで確認してください。", EditorStyles.wordWrappedMiniLabel);
        }
    }
}
