using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace AoLauncher
{
    // A thin wrapper over the Windows Credential Manager. We namespace every target with
    // a prefix so the account picker can enumerate only the launcher's own credentials.
    public static class Credentials
    {
        public const string Prefix = "AoLauncher:";

        public class Account
        {
            public string Target;    // full target incl. prefix
            public string Label;     // target without prefix, for display
            public string Username;
            public string Password;
        }

        private const int CRED_TYPE_GENERIC = 1;
        private const int CRED_PERSIST_LOCAL_MACHINE = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CREDENTIAL
        {
            public uint Flags;
            public uint Type;
            public string TargetName;
            public string Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public uint CredentialBlobSize;
            public IntPtr CredentialBlob;
            public uint Persist;
            public uint AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias;
            public string UserName;
        }

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CredReadW")]
        private static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CredWriteW")]
        private static extern bool CredWrite(ref CREDENTIAL credential, uint flags);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CredEnumerateW")]
        private static extern bool CredEnumerate(string filter, int flags, out int count, out IntPtr credentials);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CredDeleteW")]
        private static extern bool CredDelete(string target, int type, int flags);

        [DllImport("advapi32.dll")]
        private static extern void CredFree(IntPtr buffer);

        // Removes one of the launcher's own credentials (prefix added here). True if it existed.
        public static bool Delete(string label)
        {
            return CredDelete(Prefix + label, CRED_TYPE_GENERIC, 0);
        }

        public static void Save(string label, string username, string password)
        {
            string target = Prefix + label;
            byte[] blob = Encoding.Unicode.GetBytes(password ?? "");
            IntPtr blobPtr = Marshal.AllocHGlobal(blob.Length);
            try
            {
                Marshal.Copy(blob, 0, blobPtr, blob.Length);
                var cred = new CREDENTIAL
                {
                    Type = CRED_TYPE_GENERIC,
                    TargetName = target,
                    CredentialBlobSize = (uint)blob.Length,
                    CredentialBlob = blobPtr,
                    Persist = CRED_PERSIST_LOCAL_MACHINE,
                    UserName = username ?? ""
                };
                if (!CredWrite(ref cred, 0))
                    throw new InvalidOperationException("CredWrite failed: " + Marshal.GetLastWin32Error());
            }
            finally
            {
                Marshal.FreeHGlobal(blobPtr);
            }
        }

        public static Account Read(string target)
        {
            IntPtr ptr;
            if (!CredRead(target, CRED_TYPE_GENERIC, 0, out ptr))
                return null;
            try
            {
                var cred = (CREDENTIAL)Marshal.PtrToStructure(ptr, typeof(CREDENTIAL));
                string pwd = "";
                if (cred.CredentialBlobSize > 0 && cred.CredentialBlob != IntPtr.Zero)
                    pwd = Marshal.PtrToStringUni(cred.CredentialBlob, (int)(cred.CredentialBlobSize / 2));
                return new Account
                {
                    Target = cred.TargetName,
                    Label = cred.TargetName != null && cred.TargetName.StartsWith(Prefix)
                            ? cred.TargetName.Substring(Prefix.Length) : cred.TargetName,
                    Username = cred.UserName,
                    Password = pwd
                };
            }
            finally
            {
                CredFree(ptr);
            }
        }

        // Lists the labels (prefix stripped) of every credential this app owns.
        public static List<string> ListLabels()
        {
            var result = new List<string>();
            int count;
            IntPtr credsPtr;
            if (!CredEnumerate(Prefix + "*", 0, out count, out credsPtr))
                return result;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    IntPtr p = Marshal.ReadIntPtr(credsPtr, i * IntPtr.Size);
                    var cred = (CREDENTIAL)Marshal.PtrToStructure(p, typeof(CREDENTIAL));
                    if (cred.TargetName != null && cred.TargetName.StartsWith(Prefix))
                        result.Add(cred.TargetName.Substring(Prefix.Length));
                }
            }
            finally
            {
                CredFree(credsPtr);
            }
            return result;
        }
    }
}
