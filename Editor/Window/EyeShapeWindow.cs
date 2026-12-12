using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Samon.FacialExpressionEditor.Editor
{
    internal sealed class EyeShapeWindow : EditorWindow
    {
        internal Func<bool> IsValid;
        internal Action<string, float> Preview, Commit;
        internal Action<string> Closed;
        private ExpressionSet _set;
        private int _index;
        private string _direction, _search, _candidate;
        private string[] _names, _filtered;
        private float _weight;
        private Vector2 _scroll;

        internal void Open(ExpressionSet set, Mesh mesh, int index, string search, Rect parent)
        {
            _set = set;
            _index = index;
            _direction = ManualEyeLook.Labels[index + 1];
            _names = Enumerable.Range(0, mesh.blendShapeCount).Select(mesh.GetBlendShapeName).ToArray();
            _candidate = set.eyeLookShapes[index];
            _weight = set.eyeLookWeights[index];
            Filter(search);
            titleContent = new GUIContent("視線操作　" + _direction);
            minSize = new Vector2(360, 250);
            position = new Rect(parent.x + 16, parent.y + 48, 460, Mathf.Clamp(parent.height - 90, 300, 560));
            ShowUtility();
        }

        private void Filter(string search)
        {
            _search = search;
            var text = search.Trim();
            _filtered = _names.Where(n => n.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            _scroll = Vector2.zero;
        }

        private void Update()
        {
            if (IsValid == null || !IsValid()) Close();
        }

        private void OnDisable() => Closed?.Invoke(_search);

        private void TryShape(string name, float weight)
        {
            _candidate = name;
            _weight = weight;
            Preview(name, weight);
        }

        private bool Available(string name)
        {
            var assigned = Array.IndexOf(_set.eyeLookShapes, name);
            return assigned < 0 || assigned == _index;
        }

        private void Apply()
        {
            if (!IsValid() || !Array.Exists(_names, n => n == _candidate) || !Available(_candidate)) return;
            Commit(_candidate, _weight);
            Close();
        }

        private void OnGUI()
        {
            if (IsValid == null || !IsValid()) return;
            EditorGUILayout.LabelField(_direction + "を見る　／　" + _set.eyeLookMeshPath, EditorStyles.boldLabel);
            EditorGUILayout.LabelField("スライダーで動きを試し、表情エディタのプレビューで確認します。", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("名前で検索", GUILayout.Width(70));
                var search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
                if (GUILayout.Button("クリア", GUILayout.Width(54))) search = "";
                if (search != _search) Filter(search);
            }
            const float row = 24;
            var area = GUILayoutUtility.GetRect(0, 10000, 0, 10000, GUILayout.ExpandHeight(true));
            var width = area.width - 16;
            if (_filtered.Length == 0) GUI.Label(area, "該当するシェイプキーはありません。");
            _scroll = GUI.BeginScrollView(area, _scroll, new Rect(0, 0, width, _filtered.Length * row));
            var first = Mathf.Max(0, Mathf.FloorToInt(_scroll.y / row));
            var end = Mathf.Min(_filtered.Length, Mathf.CeilToInt((_scroll.y + area.height) / row));
            for (var i = first; i < end; i++)
            {
                var name = _filtered[i];
                var active = _candidate == name;
                var label = new Rect(0, i * row, width * .48f, 21);
                var slider = new Rect(label.xMax + 4, label.y, width - label.width - 4, 21);
                if (!Available(name))
                {
                    GUI.Label(label, new GUIContent(name, name));
                    GUI.Label(slider, ManualEyeLook.Labels[Array.IndexOf(_set.eyeLookShapes, name) + 1] + " に設定済み");
                    continue;
                }
                if (GUI.Button(label, new GUIContent(name, name), active ? EditorStyles.boldLabel : EditorStyles.label))
                    TryShape(name, active ? _weight : 100);
                var old = active ? _weight : 0;
                var weight = EditorGUI.Slider(slider, old, 0, 100);
                if (weight != old) TryShape(name, weight);
            }
            GUI.EndScrollView();
            var selected = !string.IsNullOrEmpty(_candidate) && _names.Contains(_candidate) && Available(_candidate);
            EditorGUILayout.LabelField(selected ? $"{_direction}　{_candidate}　{_weight:0.#}" : "未選択", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("キャンセル")) { Close(); GUIUtility.ExitGUI(); }
                using (new EditorGUI.DisabledScope(!selected))
                    if (GUILayout.Button(_direction + " に決定")) { Apply(); GUIUtility.ExitGUI(); }
            }
        }
    }
}
