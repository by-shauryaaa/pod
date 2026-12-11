using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace AgyPet.Security;

// Stores small secrets (OAuth client, refresh tokens) for the current Windows user.
public interface ISecretStore
{
    string? Read(string target);
    void Write(string target, string secret);
    void Delete(string target);
    IReadOnlyList<string> List(string targetPrefix);
}

// Windows Credential Manager generic credentials, persisted per machine (never roaming).
// Secrets never pass through exceptions: failures surface as SecretStoreException without data.
public sealed class CredentialManagerStore : ISecretStore
{
    public static CredentialManagerStore Instance { get; } = new();

    private const int CRED_TYPE_GENERIC = 1;
    private const int CRED_PERSIST_LOCAL_MACHINE = 2;
    private const int ERROR_NOT_FOUND = 1168;
    private const int MaxBlobBytes = 5 * 512;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public int Flags;
        public int Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWriteW(ref CREDENTIAL credential, int flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string target, int type, int flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredEnumerateW(string? filter, int flags, out int count, out IntPtr credentials);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);

    public string? Read(string target)
    {
        if (!CredReadW(target, CRED_TYPE_GENERIC, 0, out IntPtr ptr))
        {
            int error = Marshal.GetLastWin32Error();
            if (error == ERROR_NOT_FOUND) return null;
            throw new SecretStoreException("read", error);
        }
        try
        {
            var cred = Marshal.PtrToStructure<CREDENTIAL>(ptr);
            if (cred.CredentialBlobSize == 0 || cred.CredentialBlob == IntPtr.Zero) return "";
            var bytes = new byte[cred.CredentialBlobSize];
            Marshal.Copy(cred.CredentialBlob, bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            CredFree(ptr);
        }
    }

    public void Write(string target, string secret)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(secret);
        if (bytes.Length > MaxBlobBytes) throw new SecretStoreException("write (too large)", 0);
        IntPtr blob = Marshal.AllocHGlobal(Math.Max(1, bytes.Length));
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var cred = new CREDENTIAL
            {
                Type = CRED_TYPE_GENERIC,
                TargetName = target,
                CredentialBlobSize = bytes.Length,
                CredentialBlob = blob,
                Persist = CRED_PERSIST_LOCAL_MACHINE,
                UserName = "agPod"
            };
            if (!CredWriteW(ref cred, 0)) throw new SecretStoreException("write", Marshal.GetLastWin32Error());
        }
        finally
        {
            // Clear the unmanaged copy before freeing it.
            for (int i = 0; i < bytes.Length; i++) Marshal.WriteByte(blob, i, 0);
            Marshal.FreeHGlobal(blob);
            Array.Clear(bytes);
        }
    }

    public void Delete(string target)
    {
        if (!CredDeleteW(target, CRED_TYPE_GENERIC, 0))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != ERROR_NOT_FOUND) throw new SecretStoreException("delete", error);
        }
    }

    public IReadOnlyList<string> List(string targetPrefix)
    {
        var result = new List<string>();
        if (!CredEnumerateW(targetPrefix + "*", 0, out int count, out IntPtr list))
        {
            int error = Marshal.GetLastWin32Error();
            if (error == ERROR_NOT_FOUND) return result;
            throw new SecretStoreException("enumerate", error);
        }
        try
        {
            for (int i = 0; i < count; i++)
            {
                IntPtr credPtr = Marshal.ReadIntPtr(list, i * IntPtr.Size);
                var cred = Marshal.PtrToStructure<CREDENTIAL>(credPtr);
                if (cred.Type == CRED_TYPE_GENERIC && cred.TargetName.StartsWith(targetPrefix, StringComparison.Ordinal))
                    result.Add(cred.TargetName);
            }
        }
        finally
        {
            CredFree(list);
        }
        return result;
    }
}

// Carries only the operation and Win32 code, never a target's secret.
public sealed class SecretStoreException : Exception
{
    public int Win32Error { get; }
    public SecretStoreException(string operation, int win32Error)
        : base($"Credential Manager {operation} failed ({new Win32Exception(win32Error).NativeErrorCode})")
    {
        Win32Error = win32Error;
    }
}

// In-memory store for tests.
public sealed class MemorySecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _items = new();
    public int Count => _items.Count;
    public string? Read(string target) => _items.TryGetValue(target, out var v) ? v : null;
    public void Write(string target, string secret) => _items[target] = secret;
    public void Delete(string target) => _items.Remove(target);
    public IReadOnlyList<string> List(string targetPrefix) =>
        new List<string>(System.Linq.Enumerable.Where(_items.Keys, k => k.StartsWith(targetPrefix, StringComparison.Ordinal)));
}
