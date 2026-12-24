using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace HonamiAnimationSystem.Editor
{
    /// <summary>
    /// Collapsible bone hierarchy rebuilt from flat bone paths, shared by the avatar and mask windows.
    /// </summary>
    internal sealed class HonamiBoneTree
    {
        public sealed class Node
        {
            public int index;
            public string path;
            public string name;
            public int depth;
            public bool isExpanded = true;
            public Node parent;
            public readonly List<Node> children = new();
            public VisualElement element;
        }

        private readonly Dictionary<string, Node> _byPath = new();

        /// <summary>
        /// Every bone in depth-first order. Filled by <see cref="Build"/>.
        /// </summary>
        public readonly List<Node> Nodes = new();

        public void Clear()
        {
            _byPath.Clear();
            Nodes.Clear();
        }

        public void Add(int index, string path, string name) => _byPath[path] = new Node { index = index, path = path, name = name };

        public void Build()
        {
            var roots = new List<Node>();
            foreach (Node node in _byPath.Values)
            {
                int slash = node.path.LastIndexOf('/');
                if (slash >= 0 && _byPath.TryGetValue(node.path.Substring(0, slash), out Node parent))
                {
                    parent.children.Add(node);
                    node.parent = parent;
                }
                else
                {
                    roots.Add(node);
                }
            }

            foreach (Node root in roots) Append(root, 0);
        }

        private void Append(Node node, int depth)
        {
            node.depth = depth;
            Nodes.Add(node);
            foreach (Node child in node.children) Append(child, depth + 1);
        }

        public void ApplyVisibility(string search)
        {
            bool isSearching = !string.IsNullOrEmpty(search);
            string query = search?.ToLower() ?? "";

            foreach (Node node in Nodes)
            {
                if (node.element == null) continue;

                bool visible = isSearching
                    ? (node.name != null && node.name.ToLower().Contains(query)) || (node.path != null && node.path.ToLower().Contains(query))
                    : IsRevealed(node);
                node.element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private static bool IsRevealed(Node node)
        {
            for (Node parent = node.parent; parent != null; parent = parent.parent)
            {
                if (!parent.isExpanded) return false;
            }

            return true;
        }

        public static void AddIndentAndExpander(VisualElement row, Node node, Action onToggled)
        {
            var indent = new VisualElement();
            indent.style.width = node.depth * 14;
            row.Add(indent);

            var expandBtn = new Button();
            expandBtn.style.width = 16;
            expandBtn.style.height = 16;
            expandBtn.style.backgroundColor = Color.clear;
            expandBtn.BorderWidth(0);
            expandBtn.Padding(0);
            expandBtn.style.fontSize = 10;
            expandBtn.name = "expandBtn";
            if (node.children.Count > 0)
            {
                expandBtn.text = ExpanderSymbol(node.isExpanded);
                expandBtn.RegisterCallback<ClickEvent>(evt =>
                {
                    SetExpanded(node, !node.isExpanded, evt.altKey);
                    onToggled();
                });
            }
            row.Add(expandBtn);
        }

        private static void SetExpanded(Node node, bool expanded, bool recursive)
        {
            node.isExpanded = expanded;
            var button = node.element?.Q<Button>("expandBtn");
            if (button != null) button.text = ExpanderSymbol(expanded);

            if (!recursive) return;
            foreach (Node child in node.children) SetExpanded(child, expanded, true);
        }

        private static string ExpanderSymbol(bool expanded) => expanded ? HonamiEditorSymbols.Collapse : HonamiEditorSymbols.Expand;
    }
}
