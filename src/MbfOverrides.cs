using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>对"别人的物品"的覆盖记录：目前只有「禁用」。存 `Data/overrides.json`。</summary>
    internal static class MbfOverrides
    {
        class FileShape
        {
            public int version = 1;
            public List<Row> entries = new List<Row>();
        }

        internal class Row
        {
            public string id;
            public bool banned;
            public string note;
        }

        static Dictionary<string, Row> _map;
        static bool _loaded;

        static string Folder
        {
            get
            {
                try
                {
                    var mod = ModLoader.Mods.Find(m => m != null && m.Manifest != null && m.Manifest.ID == ModEntry.ModId);
                    if (mod != null && !string.IsNullOrEmpty(mod.FolderPath)) return Path.Combine(mod.FolderPath, "Data");
                }
                catch { }
                return Path.Combine(Application.dataPath, "..", "Mods", "MaoBingForge", "Data");
            }
        }

        static string FilePath => Path.Combine(Folder, "overrides.json");

        static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            _map = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(FilePath)) return;
                var f = JsonConvert.DeserializeObject<FileShape>(File.ReadAllText(FilePath));
                if (f?.entries == null) return;
                foreach (var r in f.entries)
                {
                    if (r == null || string.IsNullOrEmpty(r.id)) continue;
                    _map[r.id] = r;
                }
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] overrides load failed: " + ex.Message); }
        }

        static void Save()
        {
            try
            {
                System.IO.Directory.CreateDirectory(Folder);
                var f = new FileShape { entries = new List<Row>(_map.Values) };
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(f, Formatting.Indented), new System.Text.UTF8Encoding(false));
            }
            catch (Exception ex) { ModEntry.Log?.Warning("[MaoBingForge] overrides save failed: " + ex.Message); }
        }

        internal static bool IsBanned(string id)
        {
            Load();
            return !string.IsNullOrEmpty(id) && _map.TryGetValue(id, out var r) && r.banned;
        }

        internal static void SetBanned(string id, bool banned)
        {
            Load();
            if (string.IsNullOrEmpty(id)) return;
            if (!_map.TryGetValue(id, out var r)) { r = new Row { id = id }; _map[id] = r; }
            r.banned = banned;
            Save();
            ModEntry.Log?.Log($"[MaoBingForge] {(banned ? "ban" : "unban")} {id}");
        }

        internal static int BannedCount
        {
            get
            {
                Load();
                int n = 0;
                foreach (var r in _map.Values) if (r.banned) n++;
                return n;
            }
        }

        internal static void ClearAll()
        {
            Load();
            _map.Clear();
            Save();
        }
    }
}
