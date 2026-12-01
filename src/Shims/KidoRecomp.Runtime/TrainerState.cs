using System;
using System.Reflection;
using UnityEngine;

namespace KidoRecomp.Runtime
{
    public static class TrainerState
    {
        // Damage presets: 0=1x, 1=2x, 2=5x, 3=10x, 4=OHKO (秒杀)
        private static readonly int[] DamageMultipliers = new[] { 1, 2, 5, 10, 99999 };
        private static readonly string[] DamageLabels = new[] { "1x (原版)", "2x 伤害", "5x 伤害", "10x 伤害", "一击必杀" };

        // Game speed presets: 0=0.5x, 1=0.75x, 2=1.0x, 3=1.5x, 4=2.0x
        private static readonly float[] SpeedPresets = new[] { 0.5f, 0.75f, 1.0f, 1.5f, 2.0f };
        private static readonly string[] SpeedLabels = new[] { "0.5x 子弹时间", "0.75x 慢放", "1.0x 原速", "1.5x 加速", "2.0x 极速" };

        public static bool TrainerEnabled { get; set; } = true;
        public static bool GodMode { get; set; }
        public static bool NoCooldown { get; set; }
        public static bool InfiniteSp { get; set; }
        public static bool UnlockAllWeapons { get; set; }

        public static int DamagePresetIndex { get; set; } = 0;
        public static int SpeedPresetIndex { get; set; } = 2; // 1.0x

        private static bool _pendingInstantHeal;
        private static bool _pendingAbilityRefresh;

        // Cached reflection handles for one-click save actions
        private static bool _reflectionInitialized;
        private static MethodInfo _miGetMyGameData;
        private static MethodInfo _miGetSaveData;
        private static MethodInfo _miSaveGameData;
        private static FieldInfo _fiTeraCoin;
        private static FieldInfo _fiHaveStage;
        private static FieldInfo _fiLvMaxHp;
        private static FieldInfo _fiLvAttackPower;
        private static FieldInfo _fiLvLuckyPunch;
        private static FieldInfo _fiLvRevival;
        private static FieldInfo _fiLvCoolTime;
        private static FieldInfo _fiLvDamageDrain;
        private static Type _typeStagePanelPs4;
        private static MethodInfo _miStagePanelRefresh;
        private static Type _typeCodeGearPanelPs4;
        private static MethodInfo _miCodeGearPanelRefresh;

        public static float CurrentGameSpeed
        {
            get
            {
                if (SpeedPresetIndex < 0 || SpeedPresetIndex >= SpeedPresets.Length) return 1.0f;
                return SpeedPresets[SpeedPresetIndex];
            }
        }

        public static string CurrentDamageLabel
        {
            get
            {
                if (DamagePresetIndex < 0 || DamagePresetIndex >= DamageLabels.Length) return DamageLabels[0];
                return DamageLabels[DamagePresetIndex];
            }
        }

        public static string CurrentSpeedLabel
        {
            get
            {
                if (SpeedPresetIndex < 0 || SpeedPresetIndex >= SpeedLabels.Length) return SpeedLabels[2];
                return SpeedLabels[SpeedPresetIndex];
            }
        }

        public static void ApplyStartupConfig()
        {
            TrainerEnabled = RecompConfig.TrainerEnabled;
            GodMode = RecompConfig.StartWithGodMode;
            NoCooldown = RecompConfig.StartWithInfiniteSkills;
            InfiniteSp = RecompConfig.StartWithInfiniteSkills;
            UnlockAllWeapons = RecompConfig.StartWithAllWeapons;
        }

        // --- CIL Hook Entry Points (called directly by patched Assembly-CSharp.dll) ---

        public static bool ShouldHealKido()
        {
            if (_pendingInstantHeal)
            {
                _pendingInstantHeal = false;
                return true;
            }
            return GodMode;
        }

        public static bool ConsumePendingAbilityRefresh()
        {
            if (_pendingAbilityRefresh)
            {
                _pendingAbilityRefresh = false;
                return true;
            }
            return false;
        }

        public static void ScalePlayerDamageRef(ref int damage)
        {
            int idx = DamagePresetIndex;
            if (idx <= 0 || idx >= DamageMultipliers.Length) return;

            int mult = DamageMultipliers[idx];
            if (mult >= 99999)
            {
                damage = 9999999;
                return;
            }

            long scaled = (long)damage * mult;
            damage = scaled > 9999999L ? 9999999 : (int)scaled;
        }

        public static int GetEffectiveWeaponStage(int actualStage)
        {
            if (UnlockAllWeapons && actualStage < 32)
            {
                return 32;
            }
            return actualStage;
        }

        // --- User Actions ---

        public static void RequestInstantHeal()
        {
            _pendingInstantHeal = true;
        }

        public static void CycleDamagePreset(int delta)
        {
            int count = DamageMultipliers.Length;
            DamagePresetIndex = (DamagePresetIndex + delta % count + count) % count;
        }

        public static void CycleSpeedPreset(int delta)
        {
            int count = SpeedPresets.Length;
            SpeedPresetIndex = (SpeedPresetIndex + delta % count + count) % count;
        }

        public static bool TryAddCoins(int amount, bool setMax, out int newTotal)
        {
            newTotal = 0;
            object myData, saveSlot;
            if (!TryGetActiveSaveSlot(out myData, out saveSlot)) return false;

            try
            {
                int cur = (int)_fiTeraCoin.GetValue(saveSlot);
                long target = setMax ? 999999L : ((long)cur + amount);
                if (target > 999999L) target = 999999L;
                if (target < 0L) target = 0L;
                newTotal = (int)target;

                _fiTeraCoin.SetValue(saveSlot, newTotal);
                _miSaveGameData.Invoke(myData, new object[] { false });
                RefreshMenuPanelsIfPresent();
                return true;
            }
            catch (Exception ex)
            {
                RecompLog.Warn("TryAddCoins failed: " + ex.Message);
                return false;
            }
        }

        public static bool TryMaxAllCodeGears()
        {
            object myData, saveSlot;
            if (!TryGetActiveSaveSlot(out myData, out saveSlot)) return false;

            try
            {
                // Exact maximum CodeGear levels verified from Elen.CodeGearLevelUpPS4::OnPurchase
                _fiLvMaxHp.SetValue(saveSlot, 10);
                _fiLvAttackPower.SetValue(saveSlot, 10);
                _fiLvLuckyPunch.SetValue(saveSlot, 10);
                _fiLvRevival.SetValue(saveSlot, 1);
                _fiLvCoolTime.SetValue(saveSlot, 3);
                _fiLvDamageDrain.SetValue(saveSlot, 1);

                _miSaveGameData.Invoke(myData, new object[] { false });
                _pendingAbilityRefresh = true;
                _pendingInstantHeal = true;
                RefreshMenuPanelsIfPresent();
                return true;
            }
            catch (Exception ex)
            {
                RecompLog.Warn("TryMaxAllCodeGears failed: " + ex.Message);
                return false;
            }
        }

        public static bool TryUnlockAllStages()
        {
            object myData, saveSlot;
            if (!TryGetActiveSaveSlot(out myData, out saveSlot)) return false;

            try
            {
                // Exact maximum stage count (32 = 8 Chapters x 4 Stages) verified from Elen.MyGameDataModifier
                int cur = (int)_fiHaveStage.GetValue(saveSlot);
                if (cur < 32)
                {
                    _fiHaveStage.SetValue(saveSlot, 32);
                }
                UnlockAllWeapons = true;
                _miSaveGameData.Invoke(myData, new object[] { false });
                RefreshMenuPanelsIfPresent();
                return true;
            }
            catch (Exception ex)
            {
                RecompLog.Warn("TryUnlockAllStages failed: " + ex.Message);
                return false;
            }
        }

        public static int GetCurrentCoinsOrNegative()
        {
            object myData, saveSlot;
            if (!TryGetActiveSaveSlot(out myData, out saveSlot)) return -1;
            try
            {
                return (int)_fiTeraCoin.GetValue(saveSlot);
            }
            catch
            {
                return -1;
            }
        }

        private static bool TryGetActiveSaveSlot(out object myGameData, out object saveSlot)
        {
            myGameData = null;
            saveSlot = null;
            EnsureReflectionInitialized();
            if (_miGetMyGameData == null || _miGetSaveData == null) return false;

            try
            {
                myGameData = _miGetMyGameData.Invoke(null, null);
                if (myGameData == null) return false;
                saveSlot = _miGetSaveData.Invoke(myGameData, null);
                return saveSlot != null;
            }
            catch
            {
                return false;
            }
        }

        private static void RefreshMenuPanelsIfPresent()
        {
            try
            {
                if (_typeStagePanelPs4 != null && _miStagePanelRefresh != null)
                {
                    UnityEngine.Object[] panels = UnityEngine.Object.FindObjectsOfType(_typeStagePanelPs4);
                    if (panels != null)
                    {
                        for (int i = 0; i < panels.Length; i++)
                        {
                            if (panels[i] != null) _miStagePanelRefresh.Invoke(panels[i], null);
                        }
                    }
                }
                if (_typeCodeGearPanelPs4 != null && _miCodeGearPanelRefresh != null)
                {
                    UnityEngine.Object[] cgPanels = UnityEngine.Object.FindObjectsOfType(_typeCodeGearPanelPs4);
                    if (cgPanels != null)
                    {
                        for (int i = 0; i < cgPanels.Length; i++)
                        {
                            if (cgPanels[i] != null) _miCodeGearPanelRefresh.Invoke(cgPanels[i], null);
                        }
                    }
                }
            }
            catch { }
        }

        private static void EnsureReflectionInitialized()
        {
            if (_reflectionInitialized) return;
            _reflectionInitialized = true;

            try
            {
                Assembly csharpAsm = null;
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    if (asms[i].GetName().Name == "Assembly-CSharp")
                    {
                        csharpAsm = asms[i];
                        break;
                    }
                }
                if (csharpAsm == null) return;

                BindingFlags pubInst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                BindingFlags pubStat = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

                Type tMyData = csharpAsm.GetType("Elen.MyGameData");
                Type tSaveSlot = csharpAsm.GetType("Elen.SaveSlot");
                if (tMyData != null && tSaveSlot != null)
                {
                    _miGetMyGameData = tMyData.GetMethod("Get", pubStat);
                    _miGetSaveData = tMyData.GetMethod("get_SaveData", pubInst);
                    _miSaveGameData = tMyData.GetMethod("Save", pubInst, null, new[] { typeof(bool) }, null);

                    _fiTeraCoin = tSaveSlot.GetField("m_tera_coin", pubInst);
                    _fiHaveStage = tSaveSlot.GetField("m_have_stage", pubInst);
                    _fiLvMaxHp = tSaveSlot.GetField("m_lv_max_hp", pubInst);
                    _fiLvAttackPower = tSaveSlot.GetField("m_lv_attack_power", pubInst);
                    _fiLvLuckyPunch = tSaveSlot.GetField("m_lv_lucky_punch", pubInst);
                    _fiLvRevival = tSaveSlot.GetField("m_lv_revival", pubInst);
                    _fiLvCoolTime = tSaveSlot.GetField("m_lv_cool_time", pubInst);
                    _fiLvDamageDrain = tSaveSlot.GetField("m_lv_damage_drain", pubInst);
                }

                _typeStagePanelPs4 = csharpAsm.GetType("Elen.StagePanelPS4");
                if (_typeStagePanelPs4 != null)
                {
                    _miStagePanelRefresh = _typeStagePanelPs4.GetMethod("RefreshUI", pubInst);
                }

                _typeCodeGearPanelPs4 = csharpAsm.GetType("Elen.CodeGearPanelPS4");
                if (_typeCodeGearPanelPs4 != null)
                {
                    _miCodeGearPanelRefresh = _typeCodeGearPanelPs4.GetMethod("RefreshUI", pubInst);
                }
            }
            catch (Exception ex)
            {
                RecompLog.Warn("TrainerState reflection init warning: " + ex.Message);
            }
        }
    }
}
