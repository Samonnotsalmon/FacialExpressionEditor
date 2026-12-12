using System;
using System.Linq;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEngine;

namespace Samon.FacialExpressionEditor.Editor
{
    internal sealed class MmdFaceBody
    {
        private Transform _face;
        private bool _enabled;

        internal static string Validate(Transform root, string path, out Transform face)
        {
            face = root;
            if (string.IsNullOrEmpty(path)) return "MMD用の顔メッシュを選択してください。";
            foreach (var part in path.Split('/'))
            {
                var matches = face.Cast<Transform>().Where(t => t.name == part).Take(2).ToArray();
                if (matches.Length != 1) return "MMD用の顔が見つからないか、同名のオブジェクトがあります。対象を確認してください。 " + path;
                face = matches[0];
            }
            var renderer = face.GetComponent<SkinnedMeshRenderer>();
            if (!renderer || !renderer.sharedMesh || renderer.sharedMesh.blendShapeCount == 0)
                return "MMD用の顔にはシェイプキーを持つメッシュを指定してください。";
            return BodyConflict(root);
        }

        private static string BodyConflict(Transform root) =>
            root.Cast<Transform>().Count(t => t.name == "Body") > 1
                ? "アバター直下に Body が複数あり、アニメーションの参照先を特定できません。" : null;

        internal static string FreeName(Transform root)
        {
            var name = "Body_Original";
            for (var i = 1; root.Find(name); i++) name = "Body_Original_" + i;
            return name;
        }

        internal static void Capture(BuildContext context)
        {
            var owner = context.AvatarRootObject.GetComponentInChildren<FacialExpressionAvatar>(true);
            if (!owner || !owner.expressionSet || !owner.expressionSet.mmdConvertFaceToBody) return;
            var state = context.GetState<MmdFaceBody>();
            var error = Validate(context.AvatarRootTransform, owner.expressionSet.mmdFacePath, out state._face);
            if (error != null) throw new InvalidOperationException(error);
            state._enabled = true;
        }

        internal static void Apply(BuildContext context)
        {
            var state = context.GetState<MmdFaceBody>();
            if (!state._enabled) return;
            var root = context.AvatarRootTransform;
            var face = state._face;
            if (!face || !face.IsChildOf(root) || !face.GetComponent<SkinnedMeshRenderer>())
                throw new InvalidOperationException("MMD用の顔メッシュがビルド中に失われました。");
            var error = BodyConflict(root);
            if (error != null) throw new InvalidOperationException(error);
            var body = root.Find("Body");
            if (body == face) return;
            // Keep virtual paths until AnimatorServices rewrites all controllers on deactivation.
            var paths = context.Extension<AnimatorServicesContext>().ObjectPathRemapper;
            paths.RecordObjectTree(face);
            if (body)
            {
                paths.RecordObjectTree(body);
                body.name = FreeName(root);
            }
            if (face.parent != root) face.SetParent(root, true);
            face.name = "Body";
            paths.ClearCache();
        }
    }
}
