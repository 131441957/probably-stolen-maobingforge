using System;
using UnityEngine;

namespace MaoBingForge
{
    /// <summary>
    /// 模组入口。生命周期（0.46D）：
    ///   Init(manifest) → OnEnable()：主菜单阶段，只做注册与准备；
    ///   OnModAssetsLoaded：所有模组进 ModLoader.Mods 之后——读自身文件要放这里（Init 阶段读不到自己文件夹）；
    ///   OnDisable()：游戏关闭时。
    ///
    /// 日志一律英文：F8 控制台字体没有中文字形，中文会整行空白。
    /// </summary>
    public class ModEntry : IMod
    {
        public const string ModId = "wio.maobing_forge";

        internal static ModLog Log;
        static bool _runnerSpawned;
        static HarmonyLib.Harmony _harmony;

        public void Init(ModManifest manifest)
        {
            Log = new ModLog(manifest);
            Log.Log("[MaoBingForge] init");

            try
            {
                _harmony = new HarmonyLib.Harmony(ModId);
                _harmony.PatchAll(typeof(ModEntry).Assembly);
                Log.Log("[MaoBingForge] harmony patched");
            }
            catch (Exception ex) { Log?.Warning("[MaoBingForge] harmony patch failed: " + ex.Message); }
        }

        public void OnEnable()
        {
            try
            {
                MbfPinyin.Warmup();
                MbfConfig.Install();
                // 注意：OnEnable 阶段读不到自己文件夹，真正的读取放进 OnModAssetsLoaded
                ModHook.OnModItemDirectoryInit += MbfItems.RegisterAll;
                ModHook.OnModAssetsLoaded += _ =>
                {
                    try { MbfItems.RegisterToExisting(); } catch { }
                    // 化学：注册自定义液体 + 读反应规则表（必须等资源加载完才能读自己文件夹）
                    try { MbfChem.EnsureLoaded(); } catch { }
                    // 自定义音乐：Music/*.ogg|wav|mp3 → AudioDirectory.RegisterModClip
                    try { MbfMusic.EnsureLoaded(); } catch { }
                    // 自定义来访 NPC：装 OnGenerateCustomerNormal 钩子（数据是懒加载的）
                    try { MbfNpcCustom.EnsureLoaded(); } catch { }

                };
                // 客人生成时：记录 NPC + 按配置塞货
                ModHook.OnGenerateCustomerNormal += m => { try { MbfNpcSales.OnClientGenerated(m); } catch { } };
                // 把「模式=掉落表」的规则投进原版掉落表（官方 AddLootEntry，OnEnable 即可调用）
                try { MbfNpcSales.ApplyLootRules(); } catch { }
                SpawnHotkeyRunner();

                // 调试菜单也留一个入口，万一按键被别的 mod 抢了还能开
                try
                {
                    ModHelper.AddDebugFunction(ModId, "Interface", "MaoBingForge: open forge", MbfWindow.Open);
                }
                catch (Exception ex) { Log?.Warning("[MaoBingForge] debug entry failed: " + ex.Message); }

                Log.Log("[MaoBingForge] enabled");
            }
            catch (Exception ex) { Log?.Warning("[MaoBingForge] enable failed: " + ex.Message); }
        }

        void SpawnHotkeyRunner()
        {
            if (_runnerSpawned) return;
            try
            {
                var go = new GameObject("MaoBingForgeHotkey");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<MbfHotkeyRunner>();
                go.AddComponent<MbfGridPump>();
                _runnerSpawned = true;
            }
            catch (Exception ex) { Log?.Warning("[MaoBingForge] hotkey runner failed: " + ex.Message); }
        }

        public void OnDisable()
        {
            try
            {
                try { ModHelper.RemoveDebugFunctions(ModId); } catch { }
                Log?.Log("[MaoBingForge] disabled");
            }
            catch { }
        }
    }
}
