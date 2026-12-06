using System;
using System.IO;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public class UsageVaultState
    {
        public int TotalFeatureUses { get; set; }
        public int NextBreadMilestone { get; set; }
        public bool BreadDismissed { get; set; }
        public int BreadFedCount { get; set; }
        public bool HasChosenPaidCadence { get; set; }
        public int Free4KUsed { get; set; }
        public bool IsPro4KUnlocked { get; set; }
        public string ProLicenseKey { get; set; }
        public string UnlockedAtIso { get; set; }

        public static UsageVaultState CreateInitial()
        {
            return new UsageVaultState
            {
                TotalFeatureUses = 0,
                NextBreadMilestone = MonetizationEngine.InitialBreadUse,
                BreadDismissed = false,
                BreadFedCount = 0,
                HasChosenPaidCadence = false,
                Free4KUsed = 0,
                IsPro4KUnlocked = false,
                ProLicenseKey = "",
                UnlockedAtIso = ""
            };
        }
    }

    public static class MonetizationEngine
    {
        public const int Free4KLimit = 20;
        public const int InitialBreadUse = 10;
        public const int PaidBreadInterval = 30;
        public const int UnpaidBreadInterval = 20;
        public const int BreadStep = UnpaidBreadInterval;
        private const string RegSubKey = "Software\\GezhiAuraBar";
        private const string RegValueName = "StateBlob";

        private static readonly object _sync = new object();

        public static string GetVaultFilePath()
        {
            return Path.Combine(AppConfig.GetConfigDirectory(), "usage_vault.dat");
        }

        private static UsageVaultState DecodeFromBlob(byte[] blob)
        {
            if (blob == null) return null;
            string json = SecurityGuard.UnprotectPayload(blob);
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                UsageVaultState st = ser.Deserialize<UsageVaultState>(json);
                if (st != null)
                {
                    if (st.NextBreadMilestone < InitialBreadUse)
                    {
                        st.NextBreadMilestone = InitialBreadUse;
                    }
                    if (st.TotalFeatureUses < InitialBreadUse && st.NextBreadMilestone > InitialBreadUse)
                    {
                        st.NextBreadMilestone = InitialBreadUse;
                    }
                    if (st.BreadFedCount > 0)
                    {
                        st.HasChosenPaidCadence = true;
                    }
                }
                return st;
            }
            catch
            {
                return null;
            }
        }

        public static UsageVaultState LoadState()
        {
            lock (_sync)
            {
                UsageVaultState fileSt = null;
                UsageVaultState regSt = null;

                try
                {
                    string f = GetVaultFilePath();
                    if (File.Exists(f)) fileSt = DecodeFromBlob(File.ReadAllBytes(f));
                }
                catch { }

                try
                {
                    using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(RegSubKey))
                    {
                        if (rk != null)
                        {
                            byte[] raw = rk.GetValue(RegValueName) as byte[];
                            if (raw != null) regSt = DecodeFromBlob(raw);
                        }
                    }
                }
                catch { }

                if (fileSt == null && regSt == null)
                {
                    UsageVaultState init = UsageVaultState.CreateInitial();
                    SaveStateInternal(init);
                    return init;
                }
                if (fileSt == null) { SaveStateInternal(regSt); return regSt; }
                if (regSt == null) { SaveStateInternal(fileSt); return fileSt; }

                // Merge dual-shadow states (tamper/delete resistant)
                UsageVaultState merged = new UsageVaultState
                {
                    TotalFeatureUses = Math.Max(fileSt.TotalFeatureUses, regSt.TotalFeatureUses),
                    NextBreadMilestone = Math.Max(fileSt.NextBreadMilestone, regSt.NextBreadMilestone),
                    BreadDismissed = fileSt.BreadDismissed || regSt.BreadDismissed,
                    BreadFedCount = Math.Max(fileSt.BreadFedCount, regSt.BreadFedCount),
                    HasChosenPaidCadence = fileSt.HasChosenPaidCadence || regSt.HasChosenPaidCadence || fileSt.BreadFedCount > 0 || regSt.BreadFedCount > 0,
                    Free4KUsed = Math.Max(fileSt.Free4KUsed, regSt.Free4KUsed),
                    IsPro4KUnlocked = fileSt.IsPro4KUnlocked || regSt.IsPro4KUnlocked,
                    ProLicenseKey = !string.IsNullOrEmpty(fileSt.ProLicenseKey) ? fileSt.ProLicenseKey : (regSt.ProLicenseKey ?? ""),
                    UnlockedAtIso = !string.IsNullOrEmpty(fileSt.UnlockedAtIso) ? fileSt.UnlockedAtIso : (regSt.UnlockedAtIso ?? "")
                };
                if (!string.IsNullOrEmpty(merged.ProLicenseKey) && !SecurityGuard.VerifyActivationKey(merged.ProLicenseKey, SecurityGuard.GetMachineCode()))
                {
                    merged.IsPro4KUnlocked = false;
                    merged.ProLicenseKey = "";
                }
                return merged;
            }
        }

        private static void SaveStateInternal(UsageVaultState st)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(st);
                byte[] blob = SecurityGuard.ProtectPayload(json);

                string dir = AppConfig.GetConfigDirectory();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string f = GetVaultFilePath();
                string tmp = f + ".tmp";
                File.WriteAllBytes(tmp, blob);
                File.Copy(tmp, f, true);
                try { File.Delete(tmp); } catch { }

                using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(RegSubKey))
                {
                    if (rk != null) rk.SetValue(RegValueName, blob, RegistryValueKind.Binary);
                }
            }
            catch { }
        }

        public static int GetBreadInterval(UsageVaultState st)
        {
            return (st != null && (st.HasChosenPaidCadence || st.BreadFedCount > 0)) ? PaidBreadInterval : UnpaidBreadInterval;
        }

        public static bool RecordFeatureUseOnState(UsageVaultState st, out bool shouldPromptBread, out int totalUses)
        {
            st.TotalFeatureUses++;
            totalUses = st.TotalFeatureUses;
            if (st.NextBreadMilestone < InitialBreadUse) st.NextBreadMilestone = InitialBreadUse;
            shouldPromptBread = (!st.BreadDismissed && !st.IsPro4KUnlocked && st.TotalFeatureUses >= st.NextBreadMilestone);
            if (shouldPromptBread)
            {
                st.NextBreadMilestone = st.TotalFeatureUses + GetBreadInterval(st);
            }
            return shouldPromptBread;
        }

        public static bool RecordFeatureUse(out bool shouldPromptBread, out int totalUses)
        {
            lock (_sync)
            {
                UsageVaultState st = LoadState();
                RecordFeatureUseOnState(st, out shouldPromptBread, out totalUses);
                SaveStateInternal(st);
                return shouldPromptBread;
            }
        }

        public static void RecordBreadDecisionOnState(UsageVaultState st, bool willingToPay, bool markFed)
        {
            if (st == null) return;
            if (willingToPay)
            {
                st.HasChosenPaidCadence = true;
                if (markFed) st.BreadFedCount++;
                st.BreadDismissed = false;
                st.NextBreadMilestone = st.TotalFeatureUses + PaidBreadInterval;
            }
            else
            {
                st.BreadDismissed = false;
                int step = st.HasChosenPaidCadence ? PaidBreadInterval : UnpaidBreadInterval;
                st.NextBreadMilestone = st.TotalFeatureUses + step;
            }
        }

        public static void RecordBreadDecision(bool willingToPay, bool markFed)
        {
            lock (_sync)
            {
                UsageVaultState st = LoadState();
                RecordBreadDecisionOnState(st, willingToPay, markFed);
                SaveStateInternal(st);
            }
        }

        public static void MarkBreadFed()
        {
            RecordBreadDecision(true, true);
        }

        public static void DismissBreadPrompts()
        {
            lock (_sync)
            {
                UsageVaultState st = LoadState();
                st.BreadDismissed = true;
                SaveStateInternal(st);
            }
        }

        public static int GetRemainingFree4K(UsageVaultState st)
        {
            if (st == null) return Free4KLimit;
            if (st.IsPro4KUnlocked) return int.MaxValue;
            return Math.Max(0, Free4KLimit - st.Free4KUsed);
        }

        public static int GetRemainingFree4K()
        {
            return GetRemainingFree4K(LoadState());
        }

        public static bool CanUse4KUpscale()
        {
            return GetRemainingFree4K() > 0;
        }

        public static void ConsumeOneFree4KCredit()
        {
            lock (_sync)
            {
                UsageVaultState st = LoadState();
                if (!st.IsPro4KUnlocked)
                {
                    st.Free4KUsed++;
                    SaveStateInternal(st);
                }
            }
        }

        public static bool TryActivatePro(string inputKey, out string message)
        {
            lock (_sync)
            {
                string mc = SecurityGuard.GetMachineCode();
                if (!SecurityGuard.VerifyActivationKey(inputKey, mc))
                {
                    message = "激活码无效或与本机设备码不匹配，请核对后重试。";
                    return false;
                }

                UsageVaultState st = LoadState();
                st.IsPro4KUnlocked = true;
                st.ProLicenseKey = inputKey.Trim().ToUpperInvariant();
                st.UnlockedAtIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                SaveStateInternal(st);
                message = "激活成功！已永久解锁 4K 高清超分无限次尊享权限。";
                return true;
            }
        }
    }
}
