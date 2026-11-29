using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MaoBingForge
{
    /// <summary>
    /// 窗口右下角手柄：按住拖动 = 自由缩放。
    /// UI 元素没有 Collider，所以走 EventSystem 的拖拽接口（按钮能点说明 EventSystem 是通的）。
    /// </summary>
    internal class MbfResizer : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        static float ScaleFactor()
        {
            try
            {
                var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
                if (canvas != null && canvas.scaleFactor > 0.01f) return canvas.scaleFactor;
            }
            catch { }
            return 1f;
        }

        public void OnPointerDown(PointerEventData e) { /* 拖动从 OnDrag 开始 */ }

        public void OnDrag(PointerEventData e)
        {
            try
            {
                var w = CustomUIManager.Instance?.GetWindow(MbfWindow.WindowId);
                if (w?.Rect == null) return;

                float k = ScaleFactor();
                var cur = w.Rect.rect.size;
                float nx = Mathf.Clamp(cur.x + e.delta.x / k, 700f, 2200f);
                float ny = Mathf.Clamp(cur.y - e.delta.y / k, 460f, 1400f);
                if (Mathf.Approximately(nx, cur.x) && Mathf.Approximately(ny, cur.y)) return;

                w.SetSize(nx, ny);
                MbfWindow.StoreCustomSize(nx, ny);
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] resize failed: " + ex.Message); }
        }

        public void OnPointerUp(PointerEventData e)
        {
            try
            {
                var w = CustomUIManager.Instance?.GetWindow(MbfWindow.WindowId);
                if (w?.Rect != null)
                {
                    var s = w.Rect.rect.size;
                    MbfWindow.StoreCustomSize(s.x, s.y);
                    ModEntry.Log?.Log($"[MaoBingForge] custom size saved: {s.x:0}x{s.y:0}, re-layouting");
                    // 内容是"打开时按尺寸算好的"，所以松手后重建一次让它重排
                    MbfWindow.Open();
                }
            }
            catch { }
        }
    }
}
