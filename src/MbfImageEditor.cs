using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MaoBingForge
{
    /// <summary>
    /// 「像 P 图一样」摆图片：底下铺原版格子底纹，上面一张可拖动 / 可滚轮缩放的图。
    ///
    /// 存三个归一化参数（相对格子框）：
    ///   imgX / imgY：图片中心相对框中心的偏移（-0.5 ~ 0.5，单位=框宽/框高）
    ///   imgScale   ：图片宽度占框宽的比例（0.1 ~ 3）
    /// 生成最终贴图时按这三个值把图贴到透明底上，超出部分裁掉。
    /// </summary>
    internal class MbfImageEditor : MonoBehaviour
    {
        internal RectTransform Frame;      // 格子框
        internal RectTransform ImageRect;  // 图片
        internal Action Changed;

        float _frameW = 1f, _frameH = 1f;

        /// <summary>注意：框尺寸用「创建时请求的常量」，不读 Rect/sizeDelta——
        /// 布局组会把它改掉，读出来会让比例失真（拉满却记成 0.5）。</summary>
        internal void Setup(RectTransform frame, RectTransform image, float frameW, float frameH)
        {
            Frame = frame;
            ImageRect = image;
            _frameW = frameW > 1f ? frameW : 220f;
            _frameH = frameH > 1f ? frameH : 220f;
        }

        internal Vector2 FrameSize() => new Vector2(_frameW, _frameH);

        internal float NormX { get { var fs = FrameSize(); return ImageRect != null && fs.x > 1f ? ImageRect.anchoredPosition.x / fs.x : 0f; } }
        internal float NormY { get { var fs = FrameSize(); return ImageRect != null && fs.y > 1f ? ImageRect.anchoredPosition.y / fs.y : 0f; } }
        internal float NormScaleW { get { var fs = FrameSize(); return ImageRect != null && fs.x > 1f ? ImageRect.sizeDelta.x / fs.x : 1f; } }
        internal float NormScaleH { get { var fs = FrameSize(); return ImageRect != null && fs.y > 1f ? ImageRect.sizeDelta.y / fs.y : 1f; } }
        internal float NormScale => NormScaleW;

        /// <summary>按归一化的位置与「宽/高各自占框的比例」摆放图片。</summary>
        internal void Set(float nx, float ny, float sw, float sh)
        {
            if (Frame == null || ImageRect == null) return;
            var fs = FrameSize();
            if (fs.x < 1f || fs.y < 1f) return;

            float w = Mathf.Clamp(sw, 0.05f, 4f) * fs.x;
            float h = Mathf.Clamp(sh, 0.05f, 4f) * fs.y;
            ImageRect.sizeDelta = new Vector2(w, h);
            ImageRect.anchoredPosition = new Vector2(nx * fs.x, ny * fs.y);
        }

        /// <summary>兼容旧调用：按单个 scale 等比设置。</summary>
        internal void Set(float nx, float ny, float scale)
        {
            if (Frame == null || ImageRect == null) return;
            var fs = FrameSize();
            if (fs.x < 1f || fs.y < 1f) return;

            float w = Mathf.Clamp(scale, 0.05f, 4f) * fs.x;
            float ar = 1f;
            try
            {
                var img = ImageRect.GetComponent<Image>();
                if (img?.sprite != null && img.sprite.rect.height > 0f)
                    ar = (img.sprite.rect.height / img.sprite.rect.width) * (fs.x / fs.y);
            }
            catch { }
            Set(nx, ny, scale, scale * ar);
        }
    }

    /// <summary>挂在图片上：拖动 + 滚轮缩放。</summary>
    internal class MbfImageDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler
    {
        internal MbfImageEditor Editor;

        public void OnBeginDrag(PointerEventData e) { }

        public void OnDrag(PointerEventData e)
        {
            try
            {
                var rt = transform as RectTransform;
                if (rt == null || Editor?.Frame == null) return;
                rt.anchoredPosition += e.delta / Mathf.Max(0.01f, CanvasScale());
                Editor.Changed?.Invoke();
            }
            catch { }
        }

        public void OnScroll(PointerEventData e)
        {
            try
            {
                var rt = transform as RectTransform;
                if (rt == null || Editor?.Frame == null) return;
                var fs = Editor.FrameSize();
                float fw = fs.x;
                float fh = fs.y;
                if (fw < 1f || fh < 1f) return;

                float d = e.scrollDelta.y * 0.06f;
                bool onlyW = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                bool onlyH = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

                var size = rt.rect.size;
                if (onlyW) size.x = Mathf.Clamp(size.x + d * fw, fw * 0.05f, fw * 4f);
                else if (onlyH) size.y = Mathf.Clamp(size.y + d * fh, fh * 0.05f, fh * 4f);
                else
                {
                    size.x = Mathf.Clamp(size.x + d * fw, fw * 0.05f, fw * 4f);
                    size.y = Mathf.Clamp(size.y + d * fh, fh * 0.05f, fh * 4f);
                }
                rt.sizeDelta = size;
                Editor.Changed?.Invoke();
            }
            catch { }
        }

        static float CanvasScale()
        {
            try
            {
                var c = GameObject.FindObjectOfType<Canvas>();
                if (c != null && c.scaleFactor > 0.01f) return c.scaleFactor;
            }
            catch { }
            return 1f;
        }
    }
}
