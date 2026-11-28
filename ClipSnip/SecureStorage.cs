using System.Security.Cryptography;
using System.Text;

namespace ClipSnip;

/// <summary>
/// 履歴データの暗号化・復号。
/// Windows 標準の DPAPI を使い、今の Windows ユーザーに紐づけて暗号化する。
/// 同じユーザーでログインしていれば自動で復号でき、別のユーザーや別のPCでは読めない。
/// </summary>
public static class SecureStorage
{
    // アプリ固有の追加キー（他アプリが同じ仕組みで暗号化したデータと区別するため）
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ClipSnip.History.v1");

    public static byte[] Protect(byte[] data)
        => ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);

    public static byte[] Unprotect(byte[] data)
        => ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);
}
