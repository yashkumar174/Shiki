using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Shiki.Core.Ai;

/// <summary>
/// The person's Claude API key, kept in Windows Credential Manager (encrypted with their
/// Windows sign-in), never in settings.json or the log.
/// </summary>
public static class ClaudeKey
{
    static readonly SecretStore Store = new("Shiki/ClaudeApiKey");

    public static bool Exists => Store.Exists;
    public static string? Hint => Store.Hint;
    public static string? Read() => Testing ? ForTests() : Store.Read();

    /// <summary>This Shiki was started for a test: the person's key can't be read at all, so no test can spend their credit.</summary>
    public static bool Testing { get; set; }

    /// <summary>Tests that ask Claude run only on a key of their own, never on the person's.</summary>
    public static string? ForTests() => Environment.GetEnvironmentVariable("SHIKI_TEST_KEY") is { Length: > 0 } key ? key : null;

    public static void Save(string key) => Store.Save(key);
    public static void Remove() => Store.Remove();
}

/// <summary>One secret (an API key) in Windows Credential Manager, under its own name.</summary>
public sealed class SecretStore(string target)
{
    const int CRED_TYPE_GENERIC = 1, CRED_PERSIST_LOCAL_MACHINE = 2;

    public bool Exists => Read() != null;

    /// <summary>The last four characters, to show which key is saved without showing it.</summary>
    public string? Hint => Read() is { Length: > 8 } key ? key[^4..] : null;

    public string? Read()
    {
        if (!CredRead(target, CRED_TYPE_GENERIC, 0, out var pointer)) return null;
        try
        {
            var credential = Marshal.PtrToStructure<CREDENTIAL>(pointer);
            if (credential.CredentialBlob == IntPtr.Zero || credential.CredentialBlobSize == 0) return null;
            var bytes = new byte[credential.CredentialBlobSize];
            Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
            return Encoding.Unicode.GetString(bytes);
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public void Save(string key)
    {
        var bytes = Encoding.Unicode.GetBytes(key.Trim());
        var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var credential = new CREDENTIAL
            {
                Type = CRED_TYPE_GENERIC,
                TargetName = target,
                UserName = "Shiki",
                CredentialBlob = blob,
                CredentialBlobSize = bytes.Length,
                Persist = CRED_PERSIST_LOCAL_MACHINE,
            };
            if (!CredWrite(ref credential, 0)) throw new InvalidOperationException($"Windows couldn't save the key (error {Marshal.GetLastWin32Error()}).");
        }
        finally
        {
            Array.Clear(bytes);
            Marshal.FreeHGlobal(blob);
        }
    }

    public void Remove() => CredDelete(target, CRED_TYPE_GENERIC, 0);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CREDENTIAL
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
        public string UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredWrite(ref CREDENTIAL credential, int flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredDelete(string target, int type, int flags);

    [DllImport("advapi32.dll")]
    static extern void CredFree(IntPtr buffer);
}
