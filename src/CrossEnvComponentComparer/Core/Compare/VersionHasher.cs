using System.Security.Cryptography;
using System.Text;

namespace CrossEnvComponentComparer.Core.Compare
{
    public static class VersionHasher
    {
        public static string Hash(string canonical)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical ?? string.Empty));
                var sb = new StringBuilder(bytes.Length * 2);
                foreach (var b in bytes)
                {
                    sb.Append(b.ToString("x2"));
                }

                return sb.ToString();
            }
        }

        public static string ShortId(string hash)
        {
            return string.IsNullOrEmpty(hash) ? string.Empty : hash.Substring(0, 8);
        }

        /// <summary>Short fingerprint for item values (e.g. a function body).</summary>
        public static string Fingerprint(string text)
        {
            return "#" + ShortId(Hash(text));
        }
    }
}
