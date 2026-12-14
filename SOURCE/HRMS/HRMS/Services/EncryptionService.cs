using System.Security.Cryptography;
using System.Text;

namespace HRMS.Services
{
    /// <summary>
    /// Dịch vụ bảo mật dữ liệu cá nhân theo Nghị định 13/2023/NĐ-CP:
    /// - Mã hóa/Giải mã đối xứng AES-256 với IV dẫn xuất xác định từ HMAC-SHA256 để vẫn hỗ trợ kiểm tra UNIQUE trên CSDL.
    /// - Che bớt ký tự nhạy cảm (Masking) khi hiển thị cho người không có quyền chuyên môn.
    /// - Băm mật khẩu một chiều bằng SHA-256.
    /// </summary>
    public class EncryptionService
    {
        private readonly byte[] _aesKey;
        private readonly byte[] _hmacKey;

        public EncryptionService(IConfiguration configuration)
        {
            string rawAes = configuration["Security:AesKeyBase64"] ?? "SFJNUy1hZXMtMjU2LXNlY3JldC1rZXktMjAyNi12biE=";
            string rawHmac = configuration["Security:HmacKeyBase64"] ?? "SFJNUy1obWFjLXNoYTI1Ni1kZXRlcm1pbmlzdGljLWl2";

            _aesKey = Normalize32Bytes(rawAes);
            _hmacKey = Normalize32Bytes(rawHmac);
        }

        private static byte[] Normalize32Bytes(string base64OrText)
        {
            try
            {
                byte[] decoded = Convert.FromBase64String(base64OrText);
                if (decoded.Length == 32) return decoded;
                return SHA256.HashData(decoded);
            }
            catch
            {
                return SHA256.HashData(Encoding.UTF8.GetBytes(base64OrText));
            }
        }

        /// <summary>
        /// Mã hóa chuỗi văn bản gốc sang chuỗi Base64 chuẩn AES-256-CBC (tiền tố "AES256:").
        /// </summary>
        public string Encrypt(string? plainText)
        {
            if (string.IsNullOrWhiteSpace(plainText)) return "";
            string clean = plainText.Trim();
            if (clean.StartsWith("AES256:")) return clean;

            byte[] plainBytes = Encoding.UTF8.GetBytes(clean);
            byte[] hmac = HMACSHA256.HashData(_hmacKey, plainBytes);
            byte[] iv = hmac[..16];

            using var aes = Aes.Create();
            aes.KeySize = 256;
            aes.Key = _aesKey;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            using var encryptor = aes.CreateEncryptor();
            byte[] cipherBytes = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);

            byte[] combined = new byte[16 + cipherBytes.Length];
            Buffer.BlockCopy(iv, 0, combined, 0, 16);
            Buffer.BlockCopy(cipherBytes, 0, combined, 16, cipherBytes.Length);

            return "AES256:" + Convert.ToBase64String(combined);
        }

        /// <summary>
        /// Giải mã chuỗi AES-256 về văn bản gốc để phục vụ nghiệp vụ được cấp quyền.
        /// </summary>
        public string Decrypt(string? cipherText)
        {
            if (string.IsNullOrWhiteSpace(cipherText)) return "";
            if (!cipherText.StartsWith("AES256:")) return cipherText;

            try
            {
                byte[] combined = Convert.FromBase64String(cipherText["AES256:".Length..]);
                if (combined.Length <= 16) return "";

                byte[] iv = combined[..16];
                byte[] cipherBytes = combined[16..];

                using var aes = Aes.Create();
                aes.KeySize = 256;
                aes.Key = _aesKey;
                aes.IV = iv;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;

                using var decryptor = aes.CreateDecryptor();
                byte[] plainBytes = decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
                return Encoding.UTF8.GetString(plainBytes);
            }
            catch
            {
                return "[Dữ liệu mã hóa]";
            }
        }

        /// <summary>
        /// Ẩn bớt ký tự nhạy cảm (chỉ giữ lại 4 ký tự cuối, ví dụ: ********6789).
        /// </summary>
        public string MaskValue(string? encryptedOrPlain, bool canViewFull)
        {
            string plain = Decrypt(encryptedOrPlain);
            if (string.IsNullOrEmpty(plain)) return "—";
            if (canViewFull) return plain;
            if (plain.Length <= 4) return new string('*', plain.Length);
            return new string('*', plain.Length - 4) + plain[^4..];
        }

        public static string HashPasswordSha256(string password)
        {
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
            return Convert.ToHexString(bytes);
        }
    }
}
