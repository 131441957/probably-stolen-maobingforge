using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MaoBingForge
{
    /// <summary>
    /// 导入 / 导出：一件作品 = 一个 `.mbfpkg`（zip 里放 item.json + 图片原文件）。
    ///
    /// 为什么不用文件对话框：游戏内没有原生文件选择器，改用它也能用的**约定目录**流程——
    ///   · 导出 → `&lt;ModFolder&gt;\Export\&lt;id&gt;.mbfpkg`
    ///   · 导入 → 把 `.mbfpkg` 丢进 `&lt;ModFolder&gt;\Import\`，在界面点「导入」，
    ///            成功的包会被移到 `Import\done\`，失败的留在原处并在日志说明原因。
    /// 零对话框、可预测，也不依赖任何 UI 库。
    /// </summary>
    internal static class MbfPack
    {
        internal static string ExportFolder => Path.Combine(MbfItems.ModFolder, "Export");
        internal static string ImportFolder => Path.Combine(MbfItems.ModFolder, "Import");
        internal static string ImportDoneFolder => Path.Combine(ImportFolder, "done");

        const string ItemEntry = "item.json";
        const string ImageEntry = "image";

        // ---------------- 导出 ----------------

        /// <summary>导出单件，返回生成的文件路径（失败返回 null）。</summary>
        internal static string ExportOne(string id)
        {
            try
            {
                var it = MbfItems.All.Find(x => x.id == id);
                if (it == null) { ModEntry.Log?.Warning("[MaoBingForge] export: item not found " + id); return null; }

                System.IO.Directory.CreateDirectory(ExportFolder);
                string path = Path.Combine(ExportFolder, SafeName(it.id) + ".mbfpkg");
                if (File.Exists(path)) File.Delete(path);

                using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    // ① item.json（带上导出标记，避免别人误以为是完整存档）
                    var payload = new JObject
                    {
                        ["format"] = "maobingforge.item",
                        ["version"] = 1,
                        ["item"] = JObject.FromObject(it),
                    };
                    WriteText(zip, ItemEntry, payload.ToString(Formatting.Indented));

                    // ② 图片（原文件原样打包，不重编码）
                    string imgPath = ResolveImagePath(it.image);
                    if (imgPath != null && File.Exists(imgPath))
                    {
                        var entry = zip.CreateEntry(ImageEntry + Path.GetExtension(imgPath), CompressionLevel.Optimal);
                        using (var es = entry.Open())
                        using (var src = File.OpenRead(imgPath))
                            src.CopyTo(es);
                    }
                }

                ModEntry.Log?.Log($"[MaoBingForge] exported: {it.id} -> {path}");
                return path;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] export failed for " + id + ": " + ex.Message);
                return null;
            }
        }

        /// <summary>导出全部自建物品，返回成功件数。</summary>
        internal static int ExportAll()
        {
            int n = 0;
            foreach (var it in MbfItems.All.ToArray())
                if (ExportOne(it.id) != null) n++;
            ModEntry.Log?.Log($"[MaoBingForge] exported {n} item(s) to {ExportFolder}");
            return n;
        }

        // ---------------- 导入 ----------------

        /// <summary>导入 Import 目录里所有 .mbfpkg，返回 (成功, 失败)。</summary>
        /// <summary>一个 .mbfpkg 解析出来的内容（还没落盘）。</summary>
        internal sealed class PackPayload
        {
            public string path;
            public MbfItems.CustomItem item;
            public string imageName;
            public byte[] imageBytes;
            public string plannedId;      // 规划好的新 id（同批内唯一）
        }

        /// <summary>
        /// 导入 Import 目录下所有包。**分两遍**：
        ///   ① 解析全部包 + 给每个包规划唯一 id（同批内互相避让，避免同 id 的包导两次变重复）；
        ///   ② 落盘，并把种子的 `harvestId` / `harvestIdSmall` / `harvestIdLarge` 一起改到新果实 id 上。
        /// 老实现只改 `item.id`，种子仍指着旧果实 id → 「同一个包导两次」后种下去收不出东西。
        /// </summary>
        internal static (int ok, int fail) ImportAll()
        {
            int ok = 0, fail = 0;
            try
            {
                System.IO.Directory.CreateDirectory(ImportFolder);
                var files = System.IO.Directory.GetFiles(ImportFolder, "*.mbfpkg", SearchOption.TopDirectoryOnly);

                // ① 解析 + 规划
                var payloads = new List<PackPayload>();
                foreach (var f in files)
                {
                    var p = ReadPack(f);
                    if (p == null) fail++;
                    else payloads.Add(p);
                }

                var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var it in MbfItems.All) if (it != null && !string.IsNullOrEmpty(it.id)) taken.Add(it.id);

                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in payloads)
                {
                    p.plannedId = Reserve(p.item.id, taken);
                    if (!map.ContainsKey(p.item.id)) map[p.item.id] = p.plannedId;
                }

                // ② 落盘
                foreach (var p in payloads)
                {
                    if (ApplyPack(p, map)) { ok++; MoveToDone(p.path); }
                    else fail++;
                }

                ModEntry.Log?.Log($"[MaoBingForge] import: {ok} ok, {fail} failed (from {ImportFolder})");
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] import scan failed: " + ex.Message);
            }
            return (ok, fail);
        }

        /// <summary>只解析一个包，不落盘。失败返回 null。</summary>
        static PackPayload ReadPack(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var payload = new PackPayload { path = path };

                using (var fs = File.OpenRead(path))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    var jsonEntry = zip.GetEntry(ItemEntry);
                    if (jsonEntry == null) { ModEntry.Log?.Warning("[MaoBingForge] import: no item.json in " + Path.GetFileName(path)); return null; }

                    string json;
                    using (var s = jsonEntry.Open())
                    using (var sr = new StreamReader(s, Encoding.UTF8))
                        json = sr.ReadToEnd();

                    var root = JObject.Parse(json);
                    var itemToken = root["item"];
                    if (itemToken == null) { ModEntry.Log?.Warning("[MaoBingForge] import: bad json"); return null; }
                    payload.item = itemToken.ToObject<MbfItems.CustomItem>();

                    // 图片条目：image.png / image.jpg 都可能
                    foreach (var e in zip.Entries)
                    {
                        if (e.FullName == ItemEntry) continue;
                        if (!e.FullName.StartsWith(ImageEntry, StringComparison.OrdinalIgnoreCase)) continue;

                        using (var s = e.Open())
                        using (var ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            payload.imageBytes = ms.ToArray();
                        }
                        payload.imageName = Path.GetFileName(e.FullName);
                        break;
                    }
                }

                if (payload.item == null || string.IsNullOrEmpty(payload.item.id)) return null;
                return payload;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] import read failed (" + Path.GetFileName(path) + "): " + ex.Message);
                return null;
            }
        }

        /// <summary>把一个包落盘：按 map 改名（含植物三处引用），图片落到 ItemImages/&lt;id&gt;&lt;ext&gt;。</summary>
        static bool ApplyPack(PackPayload payload, Dictionary<string, string> map)
        {
            try
            {
                var item = payload.item;

                item.id = string.IsNullOrEmpty(payload.plannedId) ? Remap(item.id, map) : payload.plannedId;
                item.harvestId = Remap(item.harvestId, map);
                item.harvestIdSmall = Remap(item.harvestIdSmall, map);
                item.harvestIdLarge = Remap(item.harvestIdLarge, map);

                if (payload.imageBytes != null && payload.imageBytes.Length > 0)
                {
                    string ext = Path.GetExtension(payload.imageName);
                    if (string.IsNullOrEmpty(ext)) ext = ".png";
                    string fileName = SafeName(item.id) + ext;
                    System.IO.Directory.CreateDirectory(MbfItems.ItemsFolder);
                    File.WriteAllBytes(Path.Combine(MbfItems.ItemsFolder, fileName), payload.imageBytes);
                    item.image = "ItemImages/" + fileName;      // 与运行期约定一致
                }

                MbfItems.All.Add(item);
                MbfItems.Save();
                try { MbfItems.RegisterToExisting(); } catch { }
                try { MbfItems.ClearIconCache(); } catch { }

                string renamed = (payload.plannedId != null && payload.plannedId != payload.item.id) ? " (renamed)" : "";
                ModEntry.Log?.Log($"[MaoBingForge] imported: {item.id}{renamed} harvest={item.harvestId ?? "-"} ({Path.GetFileName(payload.path)})");
                return true;
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] import failed (" + Path.GetFileName(payload.path) + "): " + ex.Message);
                return false;
            }
        }

        /// <summary>id 映射：自己命中直接用；`&lt;id&gt;_small` / `&lt;id&gt;_large` 跟着基名改；其余原样。</summary>
        static string Remap(string id, Dictionary<string, string> map)
        {
            if (string.IsNullOrEmpty(id) || map == null || map.Count == 0) return id;
            if (map.TryGetValue(id, out var direct)) return direct;

            if (id.EndsWith("_small", StringComparison.OrdinalIgnoreCase))
            {
                string b = id.Substring(0, id.Length - "_small".Length);
                if (map.TryGetValue(b, out var nb)) return nb + "_small";
            }
            if (id.EndsWith("_large", StringComparison.OrdinalIgnoreCase))
            {
                string b2 = id.Substring(0, id.Length - "_large".Length);
                if (map.TryGetValue(b2, out var nb2)) return nb2 + "_large";
            }
            return id;
        }

        /// <summary>规划一个没被占用的 id，并记进 taken（同批内互相避让）。</summary>
        static string Reserve(string id, HashSet<string> taken)
        {
            string baseId = id;
            int n = 1;
            string candidate = id;
            while (taken.Contains(candidate))
            {
                n++;
                candidate = baseId + "_imported" + (n > 2 ? n.ToString() : "");
                if (n > 999) break;
            }
            taken.Add(candidate);
            return candidate;
        }

        /// <summary>导入单个包（兼容入口，走同一套「规划 id + 修引用」流程）。</summary>
        internal static bool ImportOne(string path)
        {
            var payload = ReadPack(path);
            if (payload == null) return false;

            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in MbfItems.All) if (it != null && !string.IsNullOrEmpty(it.id)) taken.Add(it.id);

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            payload.plannedId = Reserve(payload.item.id, taken);
            map[payload.item.id] = payload.plannedId;
            return ApplyPack(payload, map);
        }

        // ---------------- 工具 ----------------

        static void MoveToDone(string path)
        {
            try
            {
                System.IO.Directory.CreateDirectory(ImportDoneFolder);
                string dest = Path.Combine(ImportDoneFolder, Path.GetFileName(path));
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(path, dest);
            }
            catch { }
        }

        /// <summary>`ItemImages/xxx.png` 或旧格式 `Items/xxx.png` 都能解析。</summary>
        static string ResolveImagePath(string rel)
        {
            try
            {
                if (string.IsNullOrEmpty(rel)) return null;
                rel = rel.Replace('\\', '/');
                string name = Path.GetFileName(rel);
                string direct = Path.Combine(MbfItems.ModFolder, rel);
                if (File.Exists(direct)) return direct;
                string inItems = Path.Combine(MbfItems.ItemsFolder, name);
                if (File.Exists(inItems)) return inItems;
            }
            catch { }
            return null;
        }

        static string SafeName(string s)
        {
            try
            {
                var sb = new StringBuilder();
                foreach (var c in s)
                {
                    if (char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.') sb.Append(c);
                    else sb.Append('_');
                }
                return sb.Length == 0 ? "item" : sb.ToString();
            }
            catch { return "item"; }
        }

        static void WriteText(ZipArchive zip, string name, string text)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
            using (var s = entry.Open())
            {
                var bytes = new UTF8Encoding(false).GetBytes(text);
                s.Write(bytes, 0, bytes.Length);
            }
        }
    }
}
