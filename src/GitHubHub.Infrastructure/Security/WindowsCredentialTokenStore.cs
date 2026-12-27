using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using GitHubHub.Application.Abstractions;
namespace GitHubHub.Infrastructure.Security;

public sealed class WindowsCredentialTokenStore(string target = "GitHubHub/GitHubToken") : ISecureTokenStore
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private long revision;
    private bool observed, observedExists;
    private long observedStamp;
    public long Revision => Interlocked.Read(ref revision);
    public Task<TokenSnapshot> ReadAsync(CancellationToken cancellationToken = default) => LockedAsync(() =>
    {
        if (!CredRead(target, 1, 0, out var pointer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == 1168) { Observe(false, 0); return new TokenSnapshot(null, Revision); }
            throw new Win32Exception(error, "无法读取 Windows 安全凭据。");
        }
        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            var stamp = ((long)credential.LastWritten.dwHighDateTime << 32) | (uint)credential.LastWritten.dwLowDateTime;
            Observe(true, stamp);
            var secret = Marshal.PtrToStringUni(credential.Blob, (int)credential.BlobSize / 2);
            return new TokenSnapshot(secret, Revision);
        }
        finally { CredFree(pointer); }
    }, cancellationToken);
    public Task SaveAsync(SecureString token, CancellationToken cancellationToken = default) => LockedAsync(() =>
    {
        if (token.Length is < 1 or > 4096) throw new ArgumentException("Token 长度无效。");
        var pointer = Marshal.SecureStringToCoTaskMemUnicode(token);
        try
        {
            for (var i = 0; i < token.Length; i++)
            {
                var value = (char)Marshal.ReadInt16(pointer, i * 2);
                if (!(char.IsAsciiLetterOrDigit(value) || value == '_')) throw new ArgumentException("Token 格式无效，请仅粘贴 GitHub Token。");
            }
            var credential = new Credential { Type = 1, TargetName = target, BlobSize = (uint)(token.Length * 2), Blob = pointer, Persist = 2, UserName = "GitHub Hub" };
            if (!CredWrite(ref credential, 0)) throw new Win32Exception(Marshal.GetLastWin32Error(), "无法写入 Windows 安全凭据。");
            Interlocked.Increment(ref revision);
            observed = false;
            return true;
        }
        finally { Marshal.ZeroFreeCoTaskMemUnicode(pointer); }
    }, cancellationToken);
    public Task DeleteAsync(CancellationToken cancellationToken = default) => LockedAsync(() =>
    {
        if (!CredDelete(target, 1, 0) && Marshal.GetLastWin32Error() != 1168) throw new Win32Exception(Marshal.GetLastWin32Error(), "无法删除 Windows 安全凭据。");
        Interlocked.Increment(ref revision);
        return true;
    }, cancellationToken);
    private void Observe(bool exists, long stamp)
    {
        if (observed && (exists != observedExists || stamp != observedStamp)) Interlocked.Increment(ref revision);
        observed = true; observedExists = exists; observedStamp = stamp;
    }
    private Task<T> LockedAsync<T>(Func<T> action, CancellationToken token) => Task.Run(async () =>
    {
        await gate.WaitAsync(token);
        try { return action(); }
        finally { gate.Release(); }
    }, token);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags, Type;
        public string? TargetName, Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint BlobSize;
        public IntPtr Blob;
        public uint Persist, AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias, UserName;
    }
    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);
    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CredWrite(ref Credential credential, uint flags);
    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CredDelete(string target, uint type, uint flags);
    [DllImport("advapi32.dll")] private static extern void CredFree(IntPtr pointer);
}
