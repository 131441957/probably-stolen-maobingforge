using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace MaoBingForge
{
    /// <summary>
    /// 自定义音乐：把 `Mods\MaoBingForge\Music\*.ogg|wav|mp3` 读成 AudioClip，
    /// 用**官方接口** `AudioDirectory.RegisterModClip(id, clip)` 注册进游戏音频表。
    ///
    /// 0.46D 机制（反编译核实）：
    ///   · 录音机 `MachineCassettePlayer` 播的是磁带上的 `CASSETTE_CONTENT` 曲目 id；
    ///   · 真正放音走 `AudioManager.PlayMusic(id)` → `AudioDirectory.GetAudioClip(id)` → 字典里取 AudioClip；
    ///   · 字典是私有的，但游戏给了 **`AudioDirectory.RegisterModClip(identifier, clip)`**，
    ///     它会把 clip 同时塞进 `modClips` 和当前 `audioAssetDict` —— 这就是 mod 音乐的正门。
    /// 所以：我们自己载入音频 → RegisterModClip → 磁带写这个 id → 录音机就能放。
    /// </summary>
    internal static class MbfMusic
    {
        internal const string FolderName = "Music";

        static readonly List<string> _ids = new List<string>();
        static readonly Dictionary<string, string> _names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static bool _scanned;

        internal static int LoadedCount;
        internal static int FailedCount;

        internal static string Folder
        {
            get
            {
                try { return Path.Combine(MbfItems.ModFolder, FolderName); }
                catch { return FolderName; }
            }
        }

        internal static List<string> TrackIds
        {
            // 每次都扫一遍目录（便宜，靠 _ids 去重）：这样游戏运行中新丢进去的歌，
            // 点「刷新曲目」也能进来，不必为一次扫描的缓存买单。
            get { EnsureLoaded(); return _ids; }
        }

        internal static string DisplayOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return "-";
            return _names.TryGetValue(id, out var n) && !string.IsNullOrEmpty(n) ? n : id;
        }

        /// <summary>扫描 Music 目录并逐个异步载入（幂等；新放进去的文件再扫一次会补上）。</summary>
        internal static void EnsureLoaded()
        {
            _scanned = true;
            try
            {
                string dir = Folder;
                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                WriteReadme(dir);

                var loader = MbfMusicLoader.Instance;
                if (loader == null)
                {
                    ModEntry.Log?.Warning("[MaoBingForge] music loader not ready");
                    return;
                }

                foreach (var path in System.IO.Directory.GetFiles(dir))
                {
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    if (ext != ".ogg" && ext != ".wav" && ext != ".mp3") continue;

                    string name = Path.GetFileNameWithoutExtension(path);
                    string id = "mbf_music_" + TrackSuffix(name);
                    if (_ids.Contains(id))
                    {
                        // 同一首（重扫）：跳过；不同名撞了同一个 id：加名字哈希区分
                        if (_names.TryGetValue(id, out var prev) && prev == name) continue;
                        id = id + "_" + Fnv(name);
                        if (_ids.Contains(id)) continue;
                    }

                    _ids.Add(id);
                    _names[id] = name;
                    loader.StartCoroutine(loader.Load(id, path));
                    ModEntry.Log?.Log($"[MaoBingForge] music queued: {id} <- {path}");
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] music scan failed: " + ex.Message); }
        }

        internal static void OnLoaded(string id, AudioClip clip)
        {
            try
            {
                if (clip == null) { FailedCount++; return; }
                AudioDirectory.RegisterModClip(id, clip);
                LoadedCount++;
                ModEntry.Log?.Log($"[MaoBingForge] music registered: {id} ({clip.length:0.#}s)");
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] music register failed (" + id + "): " + ex.Message); }
        }

        static void WriteReadme(string dir)
        {
            try
            {
                string path = Path.Combine(dir, "放音乐到这里.txt");
                if (File.Exists(path)) return;
                string text =
                    "把自定义音乐放在这个文件夹里 / Put your custom music in this folder\r\n" +
                    "================================================================\r\n" +
                    "\r\n" +
                    "【中文】\r\n" +
                    "支持格式：.ogg / .wav / .mp3（推荐 .ogg：体积小、解码快；.wav 也行但会很大）\r\n" +
                    "文件名会变成曲目 id：mbf_music_<文件名>（只保留 a-z0-9；纯中文名会变成 u<8位哈希>）\r\n" +
                    "\r\n" +
                    "怎么用\r\n" +
                    "------\r\n" +
                    "1. 把音乐丢进本文件夹\r\n" +
                    "2. 重启游戏（运行中新放进来的文件，重启后再刷新最稳）\r\n" +
                    "3. 按 F9 → ＋新建物品 → 形态选「磁带（可播放音乐）」→ 点「刷新曲目」\r\n" +
                    "4. 曲目下拉里带 ★ 的就是你的音乐；保存后塞进录音机即可播放\r\n" +
                    "\r\n" +
                    "【English】\r\n" +
                    "Formats: .ogg / .wav / .mp3 (.ogg recommended: small and fast to decode;\r\n" +
                    "         .wav works but can be huge)\r\n" +
                    "The file name becomes the track id: mbf_music_<name> (a-z0-9 only;\r\n" +
                    "a fully Chinese file name becomes u<hash>)\r\n" +
                    "\r\n" +
                    "How to use\r\n" +
                    "----------\r\n" +
                    "1. Drop the music files here\r\n" +
                    "2. Restart the game (files added while running are best picked up after a restart)\r\n" +
                    "3. Press F9 -> + New item -> Shape kind: Cassette -> click \"Refresh\"\r\n" +
                    "4. Tracks marked with a star are yours; save the cassette and put it in a player\r\n";
                File.WriteAllText(path, text, new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>
        /// 文件名 → 稳定的 id 尾巴。
        /// **只保留 a-z0-9**（空格/横线/点/jieba 符号一律丢掉）；如果一个字母数字都没有
        /// （纯中文名，如「封茗囧菌 - 影子小姐-变声」）就退化成 `u&lt;8位FNV&gt;`。
        /// 老实现把空格和 `-` 转成 `_`，导致中文名全变成 `_____`，**多首歌撞成同一个 id、
        /// 只有第一首能进列表**（2026-11-29 玩家 报：只看到「影子小姐」看不到「绿色」）。
        /// </summary>
        static string TrackSuffix(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in (name ?? "").ToLowerInvariant())
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);

            string safe = sb.ToString();
            if (!string.IsNullOrEmpty(safe)) return safe;
            return "u" + Fnv(name);
        }

        static string Fnv(string s)
        {
            uint h = 2166136261u;
            foreach (char c in (s ?? "")) { h ^= c; h *= 16777619u; }
            return h.ToString("x8");
        }

        // 说明：原版曲目表（`AudioManager.Instance.audioDirectory.music/music2`）**故意不暴露**——
        // 自建磁带只放 Music 目录里的自定义音乐，列一堆内部 id 只是噪音（玩家 2026-11-29 定）。

        /// <summary>原版曲目（机内 music / music2 两张表）。目前 UI 不列，留给以后要做的「复用原版曲目」。</summary>
        internal static List<string> VanillaTrackIds()
        {
            var list = new List<string>();
            try
            {
                var mgr = AudioManager.Instance;
                var dir = mgr != null ? mgr.audioDirectory : null;
                if (dir == null) return list;
                if (dir.music != null) foreach (var a in dir.music) if (a != null && !string.IsNullOrEmpty(a.identifier)) list.Add(a.identifier);
                if (dir.music2 != null) foreach (var a in dir.music2) if (a != null && !string.IsNullOrEmpty(a.identifier)) list.Add(a.identifier);
            }
            catch { }
            return list;
        }
    }

    /// <summary>协程宿主：UnityWebRequestMultimedia 必须在 MonoBehaviour 上跑。</summary>
    internal class MbfMusicLoader : MonoBehaviour
    {
        static MbfMusicLoader _instance;

        internal static MbfMusicLoader Instance
        {
            get
            {
                if (_instance != null) return _instance;
                try
                {
                    var go = new GameObject("MaoBingForgeMusic");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _instance = go.AddComponent<MbfMusicLoader>();
                }
                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] music host failed: " + ex.Message); }
                return _instance;
            }
        }

        void Awake() { _instance = this; }

        internal IEnumerator Load(string id, string path)
        {
            string url = null;
            AudioType type = AudioType.UNKNOWN;
            try
            {
                url = new Uri(path).AbsoluteUri;
                string lower = path.ToLowerInvariant();
                type = lower.EndsWith(".ogg") ? AudioType.OGGVORBIS
                     : lower.EndsWith(".wav") ? AudioType.WAV
                     : AudioType.MPEG;   // Unity 里 mp3 对应 AudioType.MPEG
            }
            catch (Exception ex)
            {
                ModEntry.Log?.Warning("[MaoBingForge] music url failed (" + id + "): " + ex.Message);
                yield break;
            }

            using (var req = UnityWebRequestMultimedia.GetAudioClip(url, type))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    ModEntry.Log?.Warning($"[MaoBingForge] music load failed ({id}): {req.error}");
                    yield break;
                }
                AudioClip clip = null;
                try { clip = DownloadHandlerAudioClip.GetContent(req); }
                catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] music decode failed (" + id + "): " + ex.Message); }
                MbfMusic.OnLoaded(id, clip);
            }
        }
    }
}
