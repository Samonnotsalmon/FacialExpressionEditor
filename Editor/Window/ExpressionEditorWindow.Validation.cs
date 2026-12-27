using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using VRC.SDK3.Avatars.Components;

namespace Samon.FacialExpressionEditor.Editor
{
    internal partial class ExpressionEditorWindow
    {
        private readonly SetupReport _report = new SetupReport();
        private List<(Tab tab, string message)> _issues => _report.Issues;
        private List<string> _legacyReactionWarnings => _report.LegacyWarnings;
        private string _writeDefaultsWarning => _report.WriteDefaultsWarning;
        private bool PlacedInScene => IsPlaced(_avatar);

        internal static bool IsPlaced(FacialExpressionAvatar avatar) =>
            AvatarSetup.IsInScene(avatar) && !UnityEditor.SceneManagement.EditorSceneManager.IsPreviewSceneObject(avatar.gameObject) &&
            avatar.GetComponentInParent<VRCAvatarDescriptor>(true) &&
            UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(avatar.gameObject) == null;

        internal sealed class SetupReport
        {
            internal readonly List<(Tab tab, string message)> Issues = new List<(Tab, string)>();
            internal void CheckRequiredSettings(FacialExpressionAvatar avatar, ExpressionSet set)
            {
                var root = AvatarSetup.AvatarRootOf(avatar);
                var descriptor = root.GetComponent<VRCAvatarDescriptor>();
                Issues.Clear();
                var blink = FaceControlPlan.BlinkSetupWarning(set, root);
                if (blink != null) Issues.Add((Tab.Blink, blink));
                if (set.mmdConvertFaceToBody)
                {
                    var issue = MmdFaceBody.Validate(root.transform, set.mmdFacePath, out _);
                    if (issue != null) Issues.Add((Tab.Mmd, issue));
                }
                if (set.manualEyeLook)
                {
                    try { ManualEyeLook.Validate(set); }
                    catch (InvalidOperationException e) { Issues.Add((Tab.Eyes, e.Message)); }
                }
                if (descriptor)
                {
                    try
                    {
                        var config = LipSyncProfileUtility.Resolve(avatar);
                        if (config?.enabled == true)
                        {
                            var owners = IsPlaced(avatar) ? root.GetComponentsInChildren<FacialExpressionAvatar>(true)
                                .Where(a => LipSyncProfileUtility.Resolve(a)?.enabled == true).ToArray() : new[] { avatar };
                            LipSyncSwitchPass.ValidateOwners(root, owners);
                            var draft = LipSyncProfileUtility.Copy(config);
                            LipSyncProfileUtility.ValidateReferences(avatar, draft);
                            LipSyncSetup.Upgrade(draft, descriptor);
                            LipSyncSwitchPass.ValidateConfiguration(draft, descriptor);
                        }
                    }
                    catch (InvalidOperationException e) { Issues.Add((Tab.Lip, e.Message)); }
                }
                var rules = MotionIntegration.Rules(set, descriptor);
                foreach (var error in FaceControlPlan.MotionSetupWarnings(set, descriptor).Distinct())
                    Issues.Add((rules.Any(r => IsAfkRule(r) && error.StartsWith(r.name + "：")) ? Tab.Afk : Tab.AfkContacts, error));
            }
            internal readonly List<string> LegacyWarnings = new List<string>();
            internal int AssignedCount;
            internal readonly SelectionPages Pages = new SelectionPages();
            internal string WriteDefaultsWarning;

            internal void Evaluate(FacialExpressionAvatar avatar, bool includePages = false)
            {
                var set = avatar.expressionSet;
                var descriptor = AvatarSetup.AvatarRootOf(avatar).GetComponent<VRCAvatarDescriptor>();
                CheckRequiredSettings(avatar, set);
                // BuildPlan normalizes gesture arrays. Validate a copy so drawing does not modify user data.
                var copy = Instantiate(set);
                try
                {
                    AssignedCount = ExpressionSetUtility.AssignedExpressions(copy).Count;
                    Pages.Clear();
                    var plan = BuildPlan.Create(copy);
                    if (includePages) Pages.Collect(copy, plan);
                }
                catch (InvalidOperationException e) { Issues.Add((Tab.Menu, e.Message)); }
                finally { DestroyImmediate(copy); }
                LegacyWarnings.Clear();
                var fx = FxImporter.GetFx(descriptor);
                var sourceLayers = fx != null ? fx.layers : new UnityEditor.Animations.AnimatorControllerLayer[0];
                foreach (var group in set.reactionClips.GroupBy(c => c.layerName))
                {
                    if (set.originalGestureLayers.Contains(group.Key) || set.originalPartLayers.Contains(group.Key) ||
                        set.originalLayerSettings.Any(s => s.layerName == group.Key && s.mode == OriginalLayerMode.Disable)) continue;
                    var layers = sourceLayers.Where(l => l.name == group.Key).ToList();
                    if (layers.Count != 1)
                    { LegacyWarnings.Add("以前の反応設定の元レイヤーが見つからないか、同名で重複しています：" + group.Key); continue; }
                    if (layers[0].syncedLayerIndex >= 0 || sourceLayers.Any(l => l != layers[0] && l.stateMachine == layers[0].stateMachine))
                        LegacyWarnings.Add("以前の反応設定が同期・共有ステートマシンを参照しています：" + group.Key);
                    var clips = FxImporter.AllStates(layers[0].stateMachine).SelectMany(s => ReactionImporter.Clips(s.motion)).ToList();
                    foreach (var mapping in group)
                    {
                        if (set.FindExpression(mapping.expressionId)?.clip == null)
                            LegacyWarnings.Add("以前の反応設定の差し替えクリップが未指定・参照切れです：" + group.Key);
                        if (mapping.source == null || !clips.Contains(mapping.source))
                            LegacyWarnings.Add("以前の反応設定の元クリップが見つかりません：" + group.Key);
                    }
                }
                WriteDefaultsWarning = null;
                if (!set.mmdStopEntireFx && !set.mmdUnifyFxWriteDefaults && fx != null)
                {
                    var removed = new HashSet<string>(set.originalGestureLayers.Concat(set.originalPartLayers)
                        .Concat(set.originalLayerSettings.Where(s => s.mode == OriginalLayerMode.Disable).Select(s => s.layerName)));
                    var off = fx.layers.Where(l => !removed.Contains(l.name)).SelectMany(l => FxImporter.AllStates(l.stateMachine)
                        .Where(s => !s.writeDefaultValues).Select(s => l.name + " / " + s.name)).Take(3).ToList();
                    if (off.Count > 0) WriteDefaultsWarning = "Write Defaultsの一括ONは無効です。次の元FXはWD OFFを保持してビルドします。MMD中に表情の値が残る場合は、この設定を確認してください。\n" + string.Join("\n", off);
                }
                foreach (var warning in LegacyWarnings.Distinct()) Issues.Add((Tab.Home, warning));
            }
        }

        private void DrawBuildSetupWarnings(ExpressionSet set)
        {
            if (Event.current.type == EventType.Layout) _report.Evaluate(_avatar, _tab == Tab.Menu);

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                if (_issues.Count > 0)
                {
                    var first = _issues[0];
                    GUILayout.Label($"必須 {_issues.Count} 件  ·  ビルド中断のため他の設定も反映されません", EditorStyles.boldLabel);
                    if (GUILayout.Button(TabLabels[(int)first.tab] + " を確認", GUILayout.Width(150))) Navigate(first.tab);
                }
                else if (!PlacedInScene) GUILayout.Label("シーンのアバターへの配置を確認してください");
                else GUILayout.Label("✓ FEEの必須設定を確認済み");
                GUILayout.FlexibleSpace();
                if (_canPreview && GUILayout.Button(ShowDetail ? "右欄を閉じる" : "右欄を開く", GUILayout.Width(104)))
                {
                    _hideDetail = !_hideDetail;
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button(_writeDefaultsWarning == null ? "ホーム" : "ホーム（注意あり）", GUILayout.Width(132))) Navigate(Tab.Home);
            }
        }
    }
}
