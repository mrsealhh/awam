using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Awam.Core;

/// <summary>
/// Protects the optional plugin AI API key at rest. On Windows the key is encrypted with per-user DPAPI
/// (CurrentUser scope plus application entropy) and stored with the <c>dpapi:v1:</c> prefix. Other platforms
/// use an explicit <c>plain:v1:</c> base64 marker for compatibility only; that is encoding, not encryption.
/// </summary>
public static class PluginSecretStore
{
    public const string DpapiPrefix = "dpapi:v1:";
    public const string PlainPrefix = "plain:v1:";
    const int CryptProtectUiForbidden = 0x1;
    static readonly byte[] s_entropy = Encoding.UTF8.GetBytes("Awam.PluginAiKey.v1");

    [StructLayout(LayoutKind.Sequential)]
    struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string? szDataDescr,
        ref DataBlob pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        ref DataBlob pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr LocalFree(IntPtr hMem);

    /// <summary>True when the stored value carries a recognized protection/encoding prefix rather than legacy plaintext.</summary>
    public static bool IsProtected(string? stored) =>
        !string.IsNullOrEmpty(stored) &&
        (stored.StartsWith(DpapiPrefix, StringComparison.Ordinal) || stored.StartsWith(PlainPrefix, StringComparison.Ordinal));

    /// <summary>
    /// Protects a non-empty secret for persistence. Blank secrets return an empty string. On Windows this uses
    /// DPAPI CurrentUser scope; failures throw without including the secret and never fall back to plaintext.
    /// On non-Windows the secret is returned as <c>plain:v1:&lt;base64&gt;</c> (compatibility encoding only).
    /// </summary>
    public static string Protect(string? plain)
    {
        if (string.IsNullOrWhiteSpace(plain)) return string.Empty;
        if (!OperatingSystem.IsWindows())
            return PlainPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(plain));

        byte[] plainBytes = Encoding.UTF8.GetBytes(plain);
        IntPtr inputPtr = IntPtr.Zero;
        IntPtr entropyPtr = IntPtr.Zero;
        DataBlob output = default;
        try
        {
            inputPtr = AllocBytes(plainBytes);
            entropyPtr = AllocBytes(s_entropy);
            var input = new DataBlob { cbData = plainBytes.Length, pbData = inputPtr };
            var entropy = new DataBlob { cbData = s_entropy.Length, pbData = entropyPtr };
            if (!CryptProtectData(ref input, "Awam plugin AI key", ref entropy, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output))
            {
                int error = Marshal.GetLastWin32Error();
                throw new InvalidOperationException("Windows DPAPI failed to protect the plugin AI key (Win32 error " + error.ToString(CultureInfo.InvariantCulture) + ").");
            }
            if (output.pbData == IntPtr.Zero || output.cbData <= 0)
                throw new InvalidOperationException("Windows DPAPI returned an empty protected payload.");
            byte[] protectedBytes = new byte[output.cbData];
            Marshal.Copy(output.pbData, protectedBytes, 0, output.cbData);
            return DpapiPrefix + Convert.ToBase64String(protectedBytes);
        }
        finally
        {
            if (output.pbData != IntPtr.Zero)
            {
                ZeroNative(output.pbData, output.cbData);
                LocalFree(output.pbData);
            }
            FreeNative(ref inputPtr, plainBytes.Length);
            FreeNative(ref entropyPtr, s_entropy.Length);
            CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    /// <summary>
    /// Restores a persisted secret. Blank/corrupt values return an empty string and never throw to the UI.
    /// Legacy plaintext (no prefix) is returned unchanged so existing preferences remain readable and can be
    /// migrated to a protected value on the next save. A <c>dpapi:v1:</c> payload cannot be decrypted off Windows.
    /// </summary>
    public static string Unprotect(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return string.Empty;
        if (stored.StartsWith(DpapiPrefix, StringComparison.Ordinal))
        {
            if (!OperatingSystem.IsWindows())
            {
                RecordFailure("DPAPI payload cannot be decrypted on this platform");
                return string.Empty;
            }
            return UnprotectDpapi(stored[DpapiPrefix.Length..]);
        }
        if (stored.StartsWith(PlainPrefix, StringComparison.Ordinal))
        {
            string encoded = stored[PlainPrefix.Length..];
            if (encoded.Length == 0)
            {
                RecordFailure("empty compatibility encoding");
                return string.Empty;
            }
            try
            {
                byte[] bytes = Convert.FromBase64String(encoded);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (Exception)
            {
                RecordFailure("invalid compatibility encoding");
                return string.Empty;
            }
        }
        return stored;
    }

    static string UnprotectDpapi(string payload)
    {
        if (payload.Length == 0)
        {
            RecordFailure("empty DPAPI payload");
            return string.Empty;
        }
        byte[] cipherBytes;
        try
        {
            cipherBytes = Convert.FromBase64String(payload);
        }
        catch (Exception)
        {
            RecordFailure("invalid DPAPI base64 payload");
            return string.Empty;
        }
        if (cipherBytes.Length == 0)
        {
            RecordFailure("empty DPAPI ciphertext");
            return string.Empty;
        }

        IntPtr inputPtr = IntPtr.Zero;
        IntPtr entropyPtr = IntPtr.Zero;
        DataBlob output = default;
        byte[]? plainBytes = null;
        try
        {
            inputPtr = AllocBytes(cipherBytes);
            entropyPtr = AllocBytes(s_entropy);
            var input = new DataBlob { cbData = cipherBytes.Length, pbData = inputPtr };
            var entropy = new DataBlob { cbData = s_entropy.Length, pbData = entropyPtr };
            if (!CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, 0, out output))
            {
                int error = Marshal.GetLastWin32Error();
                RecordFailure("DPAPI unprotect failed (Win32 error " + error.ToString(CultureInfo.InvariantCulture) + ")");
                return string.Empty;
            }
            if (output.pbData == IntPtr.Zero || output.cbData <= 0)
            {
                RecordFailure("DPAPI unprotect returned an empty payload");
                return string.Empty;
            }
            plainBytes = new byte[output.cbData];
            Marshal.Copy(output.pbData, plainBytes, 0, output.cbData);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (Exception)
        {
            RecordFailure("DPAPI unprotect threw an exception");
            return string.Empty;
        }
        finally
        {
            if (output.pbData != IntPtr.Zero)
            {
                ZeroNative(output.pbData, output.cbData);
                LocalFree(output.pbData);
            }
            FreeNative(ref inputPtr, cipherBytes.Length);
            FreeNative(ref entropyPtr, s_entropy.Length);
            if (plainBytes is not null) CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    static void RecordFailure(string reason)
    {
        try
        {
            ErrorLog.Record("plugin", "PluginSecretStore: " + reason);
        }
        catch
        {
            // Diagnostics must never make secret recovery fail or leak the stored value.
        }
    }

    static IntPtr AllocBytes(byte[] bytes)
    {
        IntPtr ptr = Marshal.AllocHGlobal(Math.Max(1, bytes.Length));
        if (bytes.Length > 0) Marshal.Copy(bytes, 0, ptr, bytes.Length);
        return ptr;
    }

    static void ZeroNative(IntPtr ptr, int length)
    {
        if (ptr == IntPtr.Zero || length <= 0) return;
        for (int i = 0; i < length; i++) Marshal.WriteByte(ptr, i, 0);
    }

    static void FreeNative(ref IntPtr ptr, int length)
    {
        if (ptr == IntPtr.Zero) return;
        ZeroNative(ptr, length);
        Marshal.FreeHGlobal(ptr);
        ptr = IntPtr.Zero;
    }
}
