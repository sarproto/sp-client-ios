using System.Security.Cryptography;
using System.Text;
using TrustTunnel.Core.Platform;

namespace TrustTunnel.Platform.iOS;

/// <summary>Keychain persistence seam (supports App Group Keychain Sharing on device).</summary>
public interface IIosKeychainBridge
{
    void Save(string service, string account, string accessGroup, string value);
    string? Load(string service, string account, string accessGroup);
}

/// <summary>
/// Encrypts secrets at rest using AES-256-GCM backed by an iOS Keychain master key
/// shared via Keychain Sharing with the NEPacketTunnelProvider extension.
/// </summary>
public sealed class iOSSecretProtector : ISecretProtector
{
    public const string Prefix = "ios1:";
    public const string DefaultService = "org.trusttunnel.ui.ios.vault";
    public const string DefaultAccount = "master-key";
    public const string DefaultAccessGroup = "group.org.trusttunnel.ui";

    private readonly IIosKeychainBridge _keychain;
    private readonly string _accessGroup;
    private readonly Base64SecretProtector _legacy = new();

    public iOSSecretProtector(IIosKeychainBridge? keychain = null, string accessGroup = DefaultAccessGroup)
    {
        _keychain = keychain ?? new InMemoryIosKeychain();
        _accessGroup = accessGroup;
    }

    public string Protect(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        try
        {
            var key = GetOrCreateMasterKey();
            var plaintext = Encoding.UTF8.GetBytes(value);
            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16];
            var ciphertext = new byte[plaintext.Length];
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, plaintext, ciphertext, tag);

            var payload = new byte[12 + 16 + ciphertext.Length];
            nonce.CopyTo(payload, 0);
            tag.CopyTo(payload, 12);
            ciphertext.CopyTo(payload, 28);
            return Prefix + Convert.ToBase64String(payload);
        }
        catch
        {
            return _legacy.Protect(value);
        }
    }

    public string Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.StartsWith(Prefix, StringComparison.Ordinal))
        {
            try
            {
                var payload = Convert.FromBase64String(value[Prefix.Length..]);
                if (payload.Length < 28) return "";
                var key = GetOrCreateMasterKey();
                var plaintext = new byte[payload.Length - 28];
                using var aes = new AesGcm(key, 16);
                aes.Decrypt(payload.AsSpan(0, 12), payload.AsSpan(28), payload.AsSpan(12, 16), plaintext);
                return Encoding.UTF8.GetString(plaintext);
            }
            catch
            {
                return "";
            }
        }
        if (value.StartsWith(Base64SecretProtector.Prefix, StringComparison.Ordinal))
            return _legacy.Unprotect(value);
        return "";
    }

    private byte[] GetOrCreateMasterKey()
    {
        var existing = _keychain.Load(DefaultService, DefaultAccount, _accessGroup);
        if (!string.IsNullOrWhiteSpace(existing))
        {
            var bytes = Convert.FromBase64String(existing);
            if (bytes.Length == 32) return bytes;
        }
        var created = RandomNumberGenerator.GetBytes(32);
        _keychain.Save(DefaultService, DefaultAccount, _accessGroup, Convert.ToBase64String(created));
        return created;
    }

    private sealed class InMemoryIosKeychain : IIosKeychainBridge
    {
        private readonly Dictionary<string, string> _items = new();
        public void Save(string service, string account, string accessGroup, string value) =>
            _items[$"{accessGroup}:{service}:{account}"] = value;
        public string? Load(string service, string account, string accessGroup) =>
            _items.TryGetValue($"{accessGroup}:{service}:{account}", out var val) ? val : null;
    }
}
