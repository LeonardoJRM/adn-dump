using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace ADNBackup.Services;

/// <summary>
/// Encrypts and decrypts secrets using Windows DPAPI (LocalMachine scope)
/// without requiring external NuGet packages.
/// </summary>
public static class DpapiHelper
{
    private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;
    private const int CRYPTPROTECT_LOCAL_MACHINE = 0x4;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool CryptProtectData(
        ref DATA_BLOB pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool CryptUnprotectData(
        ref DATA_BLOB pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DATA_BLOB pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public static string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
            return string.Empty;

        byte[] data = Encoding.UTF8.GetBytes(plainText);
        var inBlob = new DATA_BLOB
        {
            cbData = data.Length,
            pbData = Marshal.AllocHGlobal(data.Length)
        };

        DATA_BLOB outBlob = default;
        try
        {
            Marshal.Copy(data, 0, inBlob.pbData, data.Length);
            bool ok = CryptProtectData(
                ref inBlob,
                "ADNBackupCredential",
                IntPtr.Zero,
                IntPtr.Zero,
                IntPtr.Zero,
                CRYPTPROTECT_UI_FORBIDDEN | CRYPTPROTECT_LOCAL_MACHINE,
                out outBlob);

            if (!ok)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "No se pudo cifrar la contraseña con DPAPI.");

            byte[] encrypted = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, encrypted, 0, outBlob.cbData);
            return Convert.ToBase64String(encrypted);
        }
        finally
        {
            Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero)
                LocalFree(outBlob.pbData);
        }
    }

    public static string Unprotect(string base64CipherText)
    {
        if (string.IsNullOrEmpty(base64CipherText))
            return string.Empty;

        byte[] encrypted = Convert.FromBase64String(base64CipherText);
        var inBlob = new DATA_BLOB
        {
            cbData = encrypted.Length,
            pbData = Marshal.AllocHGlobal(encrypted.Length)
        };

        DATA_BLOB outBlob = default;
        try
        {
            Marshal.Copy(encrypted, 0, inBlob.pbData, encrypted.Length);
            bool ok = CryptUnprotectData(
                ref inBlob,
                IntPtr.Zero,
                IntPtr.Zero,
                IntPtr.Zero,
                IntPtr.Zero,
                CRYPTPROTECT_UI_FORBIDDEN,
                out outBlob);

            if (!ok)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "No se pudo descifrar la contraseña guardada.");

            byte[] plain = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, plain, 0, outBlob.cbData);
            return Encoding.UTF8.GetString(plain);
        }
        finally
        {
            Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero)
                LocalFree(outBlob.pbData);
        }
    }
}
