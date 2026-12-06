using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public static class SecurityGuard
    {
        // Runtime XOR-masked HMAC key bytes (must match tools\Generate-ProKey.ps1 identically)
        private const byte KeyMask = 0x5A;
        private static readonly byte[] MaskedSecret = new byte[]
        {
            0x1D, 0x3F, 0x20, 0x32, 0x33, 0x79, 0x1B, 0x2F,
            0x28, 0x3B, 0x68, 0x6A, 0x68, 0x6C, 0x7B, 0x0A,
            0x28, 0x35, 0x11, 0x3F, 0x23, 0x7E, 0x62, 0x62
        };

        private static readonly byte[] DpapiEntropy = new byte[]
        {
            0x41, 0x75, 0x72, 0x61, 0x42, 0x61, 0x72, 0x56, 0x32
        };

        private static byte[] GetSecretBytes()
        {
            byte[] raw = new byte[MaskedSecret.Length];
            for (int i = 0; i < MaskedSecret.Length; i++)
            {
                raw[i] = (byte)(MaskedSecret[i] ^ KeyMask);
            }
            return raw;
        }

        public static string GetMachineCode()
        {
            string seed = Environment.MachineName ?? "AURABAR";
            try
            {
                using (RegistryKey rk = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Cryptography"))
                {
                    if (rk != null)
                    {
                        object v = rk.GetValue("MachineGuid");
                        if (v != null && !string.IsNullOrEmpty(v.ToString()))
                        {
                            seed = v.ToString();
                        }
                    }
                }
            }
            catch { }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes("AURA_ID|" + seed));
                StringBuilder sb = new StringBuilder(8);
                for (int i = 0; i < 4; i++)
                {
                    sb.Append(hash[i].ToString("X2"));
                }
                string h = sb.ToString();
                return h.Substring(0, 4) + "-" + h.Substring(4, 4);
            }
        }

        public static string ComputeHmacHex(string payload)
        {
            byte[] secret = GetSecretBytes();
            try
            {
                using (HMACSHA256 hmac = new HMACSHA256(secret))
                {
                    byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload ?? ""));
                    StringBuilder sb = new StringBuilder(hash.Length * 2);
                    for (int i = 0; i < hash.Length; i++)
                    {
                        sb.Append(hash[i].ToString("X2"));
                    }
                    return sb.ToString();
                }
            }
            finally
            {
                Array.Clear(secret, 0, secret.Length);
            }
        }

        public static byte[] ProtectPayload(string plainJson)
        {
            string sig = ComputeHmacHex(plainJson);
            string envelope = sig + "|" + plainJson;
            byte[] bytes = Encoding.UTF8.GetBytes(envelope);
            return ProtectedData.Protect(bytes, DpapiEntropy, DataProtectionScope.CurrentUser);
        }

        public static string UnprotectPayload(byte[] blob)
        {
            if (blob == null || blob.Length < 16) return null;
            try
            {
                byte[] plainBytes = ProtectedData.Unprotect(blob, DpapiEntropy, DataProtectionScope.CurrentUser);
                string envelope = Encoding.UTF8.GetString(plainBytes);
                int sep = envelope.IndexOf('|');
                if (sep <= 0) return null;
                string sig = envelope.Substring(0, sep);
                string body = envelope.Substring(sep + 1);
                string expected = ComputeHmacHex(body);
                if (!string.Equals(sig, expected, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
                return body;
            }
            catch
            {
                return null;
            }
        }

        public static bool VerifyActivationKey(string inputKey, string machineCode)
        {
            if (string.IsNullOrEmpty(inputKey)) return false;
            string clean = inputKey.Trim().ToUpperInvariant().Replace(" ", "");
            string[] parts = clean.Split('-');
            if (parts.Length != 4) return false;
            if (parts[0] != "AURA" || parts[1].Length != 4 || parts[2].Length != 4 || parts[3].Length != 4) return false;

            string nonce = parts[1];
            string providedSig = parts[2] + parts[3];

            string mc = (machineCode ?? "").Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(mc))
            {
                string expectedMachine = ComputeHmacHex(mc + ":" + nonce).Substring(0, 8);
                if (string.Equals(providedSig, expectedMachine, StringComparison.OrdinalIgnoreCase)) return true;
            }

            string expectedUniversal = ComputeHmacHex("UNIVERSAL:" + nonce).Substring(0, 8);
            return string.Equals(providedSig, expectedUniversal, StringComparison.OrdinalIgnoreCase);
        }

        public static string GenerateActivationKeyForTest(string targetCode, string nonce4)
        {
            string n = string.IsNullOrEmpty(nonce4) ? "2026" : nonce4.Trim().ToUpperInvariant();
            if (n.Length != 4) n = "2026";
            string sig = ComputeHmacHex((targetCode ?? "UNIVERSAL").Trim().ToUpperInvariant() + ":" + n).Substring(0, 8);
            return "AURA-" + n + "-" + sig.Substring(0, 4) + "-" + sig.Substring(4, 4);
        }
    }
}
