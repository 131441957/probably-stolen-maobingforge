using System;
using System.Collections.Generic;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>自建物品管理：勾选后批量删除（单个删除仍在详情区）。</summary>
    internal static class MbfItemManager
    {
        internal const string WindowId = "maobingforge_itemmgr";
        static readonly HashSet<string> _picked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static string _msg = "";

        internal static void Open()
        {
            try
            {
                var ui = CustomUIManager.Instance;
                if (ui == null) return;
                ui.CloseWindow(WindowId);
                MbfItems.Load();

                var b = CustomUIManager.Window(WindowId, MbfText.L("自建物品管理", "Custom items"), "overlay")
                    .SetSize(720f, 560f)
                    .Center()
                    .SetDraggable(true)
                    .SetCloseOnEscape(true);

                b.AddHeader(MbfText.L("自建物品管理", "Custom items"));
                b.AddLabel(MbfText.L($"共 {MbfItems.All.Count} 件，已勾选 {_picked.Count} 件",
                                     $"{MbfItems.All.Count} item(s), {_picked.Count} selected"));

                if (MbfItems.All.Count == 0)
                    b.AddWarning(MbfText.L("还没有自建物品。", "No custom items yet."));

                b.BeginScroll(360f);
                foreach (var it in MbfItems.All.ToArray())
                {
                    var item = it;
                    b.BeginRow(8f);
                    b.AddToggle("", _picked.Contains(item.id), v =>
                    {
                        if (v) _picked.Add(item.id); else _picked.Remove(item.id);
                        Open();
                    }, "pick_" + item.id);

                    string label = string.IsNullOrEmpty(item.nameZh) ? item.id : item.nameZh;
                    b.AddLabel($"{label}  ({item.id})  {item.gridW}×{item.gridH}  {item.price}");
                    b.AddFlexibleSpace();
                    b.AddButton(MbfText.L("删", "Del"), () =>
                    {
                        MbfItems.Remove(item.id);
                        _picked.Remove(item.id);
                        Open();
                    }, "del_" + item.id);
                    b.End();
                }
                b.End();

                if (!string.IsNullOrEmpty(_msg)) b.AddWarning(_msg);

                b.BeginRow(8f);
                b.AddButton(MbfText.L("全选", "Select all"), () =>
                {
                    foreach (var it in MbfItems.All) _picked.Add(it.id);
                    Open();
                }, "sel_all");
                b.AddButton(MbfText.L("清空勾选", "Clear"), () => { _picked.Clear(); Open(); }, "sel_none");
                b.AddButton(MbfText.L("删除勾选", "Delete selected"), () => DeletePicked(), "del_picked");
                b.AddFlexibleSpace();
                b.AddButton(MbfText.L("导出全部", "Export all"), () =>
                {
                    int n = MbfPack.ExportAll();
                    _msg = MbfText.L($"已导出 {n} 件到 Export 文件夹", $"Exported {n} item(s) to Export");
                    Open();
                }, "export_all");
                b.AddButton(MbfText.L("导入", "Import"), () =>
                {
                    var r = MbfPack.ImportAll();
                    _msg = MbfText.L($"导入 {r.ok} 件，失败 {r.fail} 件", $"Imported {r.ok}, failed {r.fail}");
                    Open();
                }, "import_all");
                b.AddButton(MbfText.L("关闭", "Close"), () => CustomUIManager.Instance?.CloseWindow(WindowId), "close");
                b.End();

                b.Show();
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] item manager failed: " + ex.Message); }
        }

        static void DeletePicked()
        {
            try
            {
                if (_picked.Count == 0) { _msg = MbfText.L("还没勾选任何物品", "Nothing selected"); Open(); return; }
                int n = 0;
                foreach (var id in new List<string>(_picked))
                {
                    if (MbfItems.Remove(id)) n++;
                }
                _picked.Clear();
                _msg = MbfText.L($"已删除 {n} 件", $"Deleted {n} item(s)");
                ModEntry.Log?.Log($"[MaoBingForge] batch deleted {n} custom item(s)");
                Open();
            }
            catch (Exception ex)
            {
                _msg = "delete failed: " + ex.Message;
                Open();
            }
        }
    }
}
