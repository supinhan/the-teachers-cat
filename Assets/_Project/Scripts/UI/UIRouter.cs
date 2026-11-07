using System.Collections.Generic;
using UnityEngine.UIElements;

namespace TeachersCat.UI
{
    /// <summary>页面栈：Push 盖一页，Pop 回上一页，设置页从主菜单或 ESC 菜单进入都回到来源。</summary>
    public sealed class UIRouter
    {
        private readonly VisualElement _root;
        private readonly Stack<VisualElement> _pages = new();

        public int Depth => _pages.Count;

        public UIRouter(VisualElement root) => _root = root;

        public VisualElement Push(VisualTreeAsset asset)
        {
            if (_pages.Count > 0) _pages.Peek().style.display = DisplayStyle.None;
            var page = asset.Instantiate();
            page.style.flexGrow = 1;
            page.style.position = Position.Absolute;
            page.style.left = page.style.top = page.style.right = page.style.bottom = 0;
            _root.Add(page);
            _pages.Push(page);
            UIText.Apply(page);
            return page;
        }

        public void Pop()
        {
            if (_pages.Count == 0) return;
            _pages.Pop().RemoveFromHierarchy();
            if (_pages.Count == 0) return;
            var page = _pages.Peek();
            page.style.display = DisplayStyle.Flex;
            FocusFirst(page);
        }

        public void Clear()
        {
            while (_pages.Count > 0) _pages.Pop().RemoveFromHierarchy();
        }

        /// <summary>键盘导航从第一个按钮开始。</summary>
        public static void FocusFirst(VisualElement page) => page.Q<Button>()?.Focus();
    }
}
