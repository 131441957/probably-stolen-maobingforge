using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using HarmonyLib;

namespace MaoBingForge
{
    /// <summary>
    /// 自定义 NPC 立绘（照 ChemLab 的 `ChemVendorPortrait` + 两条补丁的范式）。
    ///
    /// 链路：
    ///   ① `StoreClient.GetSprite()` —— 我们的客人返回一个**标记串** `mbf_portrait:&lt;npcId&gt;`；
    ///   ② `SpriteDict.ShowClientSprite(key)` —— 看到标记串就把原版图换成我们读进来的 PNG/JPG，
    ///      并按「原版立绘的世界高度」缩放（`StoreClientMono` 是单例，必须给非我们的客人清掉缩放）。
    ///
    /// 图片位置：`Mods\MaoBingForge\NpcPortraits\&lt;npcId&gt;.png|.jpg`（npcId 就是 `mbf_npc_xxx`）。
    /// 找不到文件就不认领 → 自动回退到原版随机农民立绘。
    /// </summary>
    internal static class MbfNpcPortrait
    {
        const string Marker = "mbf_portrait:";
        const string LogTag = "[MaoBingForge] portrait:";

        static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        /// <summary>**图库**：玩家把图片丢这里，模组只读（选图时从这里复制走，绝不修改/删除源文件）。</summary>
        internal static string Folder
        {
            get { return Path.Combine(MbfItems.ModFolder, "NpcPortraits"); }
        }

        /// <summary>**运行目录**：选中的图会被复制成 `&lt;npcId&gt;.png` 放在 `Textures\NpcPortraits\`（跟模组贴图同一棵树下）；删 NPC 时只删这里。</summary>
        internal static string BoundFolder
        {
            get { return Path.Combine(MbfItems.ModFolder, "Textures", "NpcPortraits"); }
        }

        /// <summary>按 npcId 找**已绑定**的图片（只看运行目录，不看图库）。</summary>
        internal static string FileFor(string npcId)
        {
            if (string.IsNullOrEmpty(npcId)) return null;
            try
            {
                string dir = BoundFolder;
                if (!System.IO.Directory.Exists(dir)) return null;
                foreach (var ext in new[] { ".png", ".jpg", ".jpeg" })
                {
                    string p = Path.Combine(dir, npcId + ext);
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return null;
        }

        /// <summary>`NpcPortraits` 里现有的图片文件名（给「选一张」用）。</summary>
        internal static List<string> Files()
        {
            var list = new List<string>();
            try
            {
                string dir = Folder;
                if (!System.IO.Directory.Exists(dir)) return list;
                foreach (var f in System.IO.Directory.GetFiles(dir))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".png" || ext == ".jpg" || ext == ".jpeg") list.Add(Path.GetFileName(f));
                }
                list.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch { }
            return list;
        }

        /// <summary>
        /// 从**图库**挑一张，复制成运行目录里的 `&lt;npcId&gt;.png`（源文件原封不动）。
        /// 会先清掉运行目录里该 NPC 的旧扩展名，避免 `FileFor` 命中旧图。
        /// </summary>
        internal static bool UseExisting(string npcId, string fileName)
        {
            try
            {
                if (string.IsNullOrEmpty(npcId) || string.IsNullOrEmpty(fileName)) return false;
                string src = Path.Combine(Folder, fileName);          // 图库（只读）
                if (!File.Exists(src)) return false;

                string ext = Path.GetExtension(fileName);
                if (string.IsNullOrEmpty(ext)) ext = ".png";

                System.IO.Directory.CreateDirectory(BoundFolder);

                // 清运行目录里旧的其它扩展名
                foreach (var e in new[] { ".png", ".jpg", ".jpeg" })
                {
                    string old = Path.Combine(BoundFolder, npcId + e);
                    if (File.Exists(old)) File.Delete(old);
                }

                string dst = Path.Combine(BoundFolder, npcId + ext.ToLowerInvariant());
                File.Copy(src, dst, true);
                _cache.Remove(dst);
                ModEntry.Log?.Log($"[MaoBingForge] portrait bound: {fileName} -> PortraitFiles\\{Path.GetFileName(dst)} (源文件未动)");
                return true;
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] portrait bind failed: " + ex.Message); return false; }
        }

        internal static string MarkerFor(string npcId)
        {
            return FileFor(npcId) != null ? Marker + npcId : null;
        }

        internal static bool TryParse(string marker, out string npcId)
        {
            npcId = null;
            if (string.IsNullOrEmpty(marker) || !marker.StartsWith(Marker, StringComparison.Ordinal)) return false;
            npcId = marker.Substring(Marker.Length);
            return !string.IsNullOrEmpty(npcId);
        }

        /// <summary>读一张图当 Sprite（Unity 只能解 PNG/JPG）。</summary>
        internal static Sprite Load(string npcId)
        {
            string path = FileFor(npcId);
            if (path == null) return null;
            if (_cache.TryGetValue(path, out var cached) && cached != null) return cached;

            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes))
                {
                    UnityEngine.Object.Destroy(tex);
                    ModEntry.Log?.Warning(LogTag + " 解不开（需要 PNG 或 JPG）：" + path);
                    return null;
                }
                // 中心 pivot（2026-11-29：试过底对齐 (0.5, 0)，效果更差，已还原）
                var spr = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                _cache[path] = spr;
                ModEntry.Log?.Log($"{LogTag} loaded {tex.width}x{tex.height}: {path}");
                return spr;
            }
            catch (Exception ex) { ModEntry.Log?.Warning(LogTag + " load failed: " + ex.Message); return null; }
        }
    }

    /// <summary>① 认领：我们的客人返回标记串（其余客人保持原版行为）。</summary>
    [HarmonyPatch(typeof(StoreClient), nameof(StoreClient.GetSprite))]
    internal static class MbfNpcSpriteClaimPatch
    {
        [HarmonyPostfix]
        private static void Postfix(StoreClient __instance, ref string __result)
        {
            try
            {
                if (__instance == null) return;
                if (!string.IsNullOrEmpty(__result) && __result.StartsWith("mbf_portrait:", StringComparison.Ordinal)) return;
                var m = MbfNpcPortrait.MarkerFor(__instance.identifier);
                if (!string.IsNullOrEmpty(m)) __result = m;
            }
            catch { }
        }
    }

    /// <summary>② 交付：把标记串换成我们读的图，并按原版立绘的世界高度缩放。</summary>
    [HarmonyPatch(typeof(SpriteDict), nameof(SpriteDict.ShowClientSprite))]
    internal static class MbfNpcSpriteSwapPatch
    {
        [HarmonyPostfix]
        private static void Postfix(string key, ref Sprite __result)
        {
            string npcId;
            if (!MbfNpcPortrait.TryParse(key, out npcId))
            {
                // 不是我们的客人：StoreClientMono 单例复用，必须把上一位留下的清掉
                try { MbfPortraitScaler.ResetFor(StoreClientMono.Instance?.image); } catch { }
                return;
            }

            var raw = MbfNpcPortrait.Load(npcId);
            if (raw == null) return;

            float worldH = 0.64f;
            if (__result != null && __result.pixelsPerUnit > 0f)
                worldH = __result.rect.height / __result.pixelsPerUnit;

            __result = raw;
            try { MbfPortraitScaler.ApplyTo(npcId, raw, worldH); } catch { }
        }
    }

    /// <summary>钉住缩放：只设 localScale（用 lossyScale 反算会被入场 tween 放大成巨物）。</summary>
    internal class MbfPortraitScaler : MonoBehaviour
    {
        internal float factor = 1f;
        internal float offsetY = 0f;      // 垂直微调（世界单位，正 = 往上）
        Vector3 _basePos;
        bool _captured;

        internal static void ApplyTo(string npcId, Sprite raw, float targetWorldHeight)
        {
            var mono = StoreClientMono.Instance;
            if (mono?.image == null || raw == null) return;

            float natural = raw.bounds.size.y;
            if (natural <= 0.0001f) return;

            // 每位 NPC 可以微调：倍率（1 = 自动贴合原版高度）+ 垂直偏移
            float scaleMul = 1f, offsetY = 0f;
            try
            {
                var def = MbfNpcCustom.All.Find(x => x != null && x.id == npcId);
                if (def != null)
                {
                    if (def.portraitScale > 0.005f) scaleMul = def.portraitScale;   // 允许极小值：别的玩家图片可能非常大
                    offsetY = def.portraitY;
                }
            }
            catch { }

            var scaler = mono.image.GetComponent<MbfPortraitScaler>();
            if (scaler == null) scaler = mono.image.gameObject.AddComponent<MbfPortraitScaler>();
            scaler.factor = (targetWorldHeight / natural) * scaleMul;
            scaler.offsetY = offsetY;
            scaler.Apply();

            ModEntry.Log?.Log($"[MaoBingForge] portrait applied: {npcId} factor={scaler.factor:0.####} (自动 {targetWorldHeight / natural:0.####} × 倍率 {scaleMul:0.##}) 偏移 {offsetY:0.##}");
        }

        internal void Apply()
        {
            if (!_captured) { _basePos = transform.localPosition; _captured = true; }
            Pin();
        }

        void Pin()
        {
            transform.localScale = new Vector3(factor, factor, 1f);
            if (_captured) transform.localPosition = _basePos + new Vector3(0f, offsetY, 0f);
        }

        /// <summary>
        /// 每帧钉住：客人入场有 tween / 动画会改 `localPosition` 与 `localScale`，
        /// 只在换图时设一次会被覆盖掉（玩家 反馈「上下功能无效」就是这么来的）。
        /// 同时用它判断单例是否已经换成别的客人（是就自我销毁）。
        /// </summary>
        void LateUpdate()
        {
            try
            {
                var mono = StoreClientMono.Instance;
                if (mono == null || mono.image == null || mono.image.gameObject != gameObject)
                {
                    Destroy(this);
                    return;
                }
                Pin();
            }
            catch { }
        }

        internal static void ResetFor(SpriteRenderer image)
        {
            try
            {
                if (image == null) return;
                var s = image.GetComponent<MbfPortraitScaler>();
                if (s != null) Destroy(s);
                image.transform.localScale = Vector3.one;
            }
            catch { }
        }
    }
}
