using System.Collections.Generic;
using UnityEngine;

namespace Samon.FacialExpressionEditor
{
    /// <summary>
    /// 素体ごとに1つ作る共有の表情データ（UI上の名前）。全バリアントから参照される。
    /// ジェスチャーの組（UI上の「表情セット」）は GestureSet、表情メニューの項目は MenuNode。
    /// </summary>
    public enum BlinkSourceMode { Legacy, Existing, Generated }
    public enum EyeLookSetupMode { AssignClips, GenerateFromDescriptor, GenerateFromBlendShapes }

    [CreateAssetMenu(menuName = "NotSalmon/NSL_Facial Expression Editor/表情データ", fileName = "NSL_表情データ")]
    public class ExpressionSet : ScriptableObject
    {
        // 新構成はSettings内に保存。旧データは既存の配置を維持する。
        [HideInInspector] public bool usesSettingsFolder;
        // 登録フォルダはGUIDで持つ（フォルダを移動・改名しても外れないように）。
        public List<string> libraryFolderGuids = new List<string>();
        public List<string> hiddenLibraryClipIds = new List<string>();
        public List<string> partFolders = new List<string>();
        public List<string> partCategoryOrder = new List<string>();
        public bool independentClips;
        public List<string> exclusiveGroups = new List<string>();
        public float previewHeight = 0.03f;
        public float previewZoom = 1f;
        public List<string> faceMeshPaths = new List<string>();
        public List<string> linkedObjectPaths = new List<string>();
        public bool explicitLayerSelection;
        public List<string> importLayerNames = new List<string>();
        public bool explicitMenuSelection;
        public List<OriginalMenuSelection> replacedMenuItems = new List<OriginalMenuSelection>();
        public BlinkSourceMode blinkSource;
        public bool UsesExistingBlink => blinkSource == BlinkSourceMode.Existing ||
            (blinkSource == BlinkSourceMode.Legacy && blinkAnimation != null);
        public AnimationClip blinkAnimation; // 指定時は元の瞬きアニメーションをそのまま使用。
        public AnimationClip blinkPose;
        [HideInInspector] public AnimationClip editableBlinkPose;
        public AnimationClip mouthCancelAnimation;
        [HideInInspector] public bool mouthCancelUseClipValues; // Legacy serialized field; assigned clips always supply values.
        [HideInInspector] public AnimationClip editableMouthCancelAnimation;
        [HideInInspector] public bool protectDance = true;
        [HideInInspector] public string danceParameter = "VRCEmoteFXConect";
        public List<MotionIntegrationRule> motionRules = new List<MotionIntegrationRule>();
        [HideInInspector] public bool motionRulesConfigured;
        public bool applyBaseFaceToAfk = true;
        // 標準は表情レイヤーだけを停止。予備方式ではFX playable全体を停止する。
        public bool mmdStopEntireFx;
        public bool mmdConvertFaceToBody;
        public string mmdFacePath = "";
        public bool mmdUnifyFxWriteDefaults = true;

        public float defaultTransitionDuration = 0.1f;
        public bool manualEyeLook;
        public EyeLookSetupMode eyeLookSetupMode;
        public string eyeLookMeshPath;
        // 上・下・左・右。正面では4つとも0にする。
        public string[] eyeLookShapes = new string[4];
        public float[] eyeLookWeights = { 100f, 100f, 100f, 100f };
        // 正面・上・下・左・右。視線だけを記録したクリップを指定する。
        public AnimationClip[] eyeLookPoses = new AnimationClip[5];

        public List<Expression> expressions = new List<Expression>();

        public List<GestureSet> gestureSets = new List<GestureSet>();

        // 表情メニュー。表情セットと固定の表情を、フォルダに分けて並べる。
        public List<MenuNode> menu = new List<MenuNode>();

        // メニューで何も選んでいないときのモード（MenuNode.id）。空なら、メニューで最初の表情セット。
        public string defaultModeId = "";

        // 固定の表情に切り替えたときの演出の標準（初期値は演出なし＝そのまま切り替える）。
        public SwitchEffect fixedSwitchEffect = new SwitchEffect();

        // 表情メニューで、固定の表情とパーツにサムネイルのアイコンを付ける。
        public bool menuIcons = true;
        public int menuIconSize = 128;
        public List<MenuIconOverride> menuIconOverrides = new List<MenuIconOverride>();

        public List<FacialPart> parts = new List<FacialPart>();

        // まばたきは必ず、VRChatのまばたきを止めてまばたきのアニメーションに置き換える（表情ごとにまばたきを止めても、視線は動かせる）。
        // まばたきは元アバターの設定を参照する。口キャンセルはmouthCancelAnimationの指定だけを使う。
        // 自分で編集するときだけ、下の一覧を使う。
        public bool customBlink;
        public List<BlinkShape> blinkShapes = new List<BlinkShape>();
        // 旧データの保持用。現在はクリップ指定／シェイプキーからクリップ作成を使う。
        [HideInInspector] public bool customMouthMorphs;
        [HideInInspector] public List<BlendShapeRef> mouthMorphs = new List<BlendShapeRef>();

        // 表情ごとのまばたき・リップシンクを、元FXから取り込み済みか（この機能より前に作った表情データのため）。
        public bool faceControlImported;

        // 元FXの反応クリップのみ差し替える。反応の制御と順序は元FXを使う。
        public List<ReactionClip> reactionClips = new List<ReactionClip>();
        public List<string> reactionFixedPassthroughProperties = new List<string>();

        // 旧方式の簡易反応。既存設定の互換性を維持する。
        public List<ContactTrigger> contactTriggers = new List<ContactTrigger>();

        // 顔を動かしている元FXのレイヤーの扱い（指定が無いものはそのまま使う）。
        public List<OriginalLayerSetting> originalLayerSettings = new List<OriginalLayerSetting>();

        // マテリアルのパラメータを記録したときに選んでいたマテリアル（メッシュのパスとパラメータ名 → スロット）。
        // アニメーションのマテリアルの値はメッシュの全マテリアルに同じ値で入るので、マテリアルごとに初期値が違うとき、
        // 記録していない表情やパーツOFFで戻す値は、このマテリアルの値にする。
        public List<MaterialPropertySource> materialPropertySources = new List<MaterialPropertySource>();

        // 元FXのジェスチャーレイヤー名。ビルド時に取り除き、その位置に生成した表情レイヤーを入れる。
        public List<string> originalGestureLayers = new List<string>();

        // 元FXのパーツ用レイヤー名。ビルド時に取り除き、その位置に生成したパーツレイヤーを入れる。
        public List<string> originalPartLayers = new List<string>();

        // 旧形式の固定メニュー。表情メニュー（menu）へ移したら空にする。
        [HideInInspector] public List<FixedMenuFolder> fixedMenu = new List<FixedMenuFolder>();

        public Expression FindExpression(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return expressions.Find(e => e.id == id);
        }

        public GestureSet FindGestureSet(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return gestureSets.Find(s => s.id == id);
        }

        public float GetTransitionDuration(Expression expression)
        {
            return expression != null && expression.overrideTransitionDuration
                ? expression.transitionDuration
                : defaultTransitionDuration;
        }

        /// <summary>
        /// 固定の表情に切り替えたときに使う演出。演出なしなら null。
        /// </summary>
        public SwitchEffect GetFixedSwitchEffect(Expression expression)
        {
            SwitchEffect effect;
            switch (expression.fixedSwitchMode)
            {
                case SwitchEffectMode.None: return null;
                case SwitchEffectMode.Custom: effect = expression.fixedSwitchEffect; break;
                default: effect = fixedSwitchEffect; break;
            }
            return effect != null && effect.enabled && (effect.useCommonBlink || FindExpression(effect.betweenExpressionId) != null) ? effect : null;
        }

        private void OnValidate()
        {
            foreach (var gestureSet in gestureSets) gestureSet.mapping.EnsureSize();
        }
    }

    /// <summary>
    /// マテリアルのパラメータ（_Color2nd など、成分は含まない）を記録したときに選んでいたマテリアルのスロット。
    /// </summary>
    [System.Serializable]
    public class MaterialPropertySource
    {
        public string path;
        public string property;
        public int slot;
    }
}
