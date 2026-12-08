using System.Security.Cryptography;
using System.Text;

namespace ProductionApp.Common;

// Формат SCRAM-SHA-256 PostgreSQL: в ALTER ROLE передаём проверочное значение, а не пароль.
// Используются готовые криптографические средства .NET; нормализация совпадает с Npgsql 8.
internal static class PasswordVerifier
{
    public static string Create(string password)
    {
        const int iterations = 4096;
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] salted = Rfc2898DeriveBytes.Pbkdf2(password.Normalize(NormalizationForm.FormKC), salt, iterations, HashAlgorithmName.SHA256, 32);
        byte[] client = HMACSHA256.HashData(salted, Encoding.UTF8.GetBytes("Client Key"));
        byte[] server = HMACSHA256.HashData(salted, Encoding.UTF8.GetBytes("Server Key"));
        try
        {
            byte[] stored = SHA256.HashData(client);
            return $"SCRAM-SHA-256${iterations}:{Convert.ToBase64String(salt)}${Convert.ToBase64String(stored)}:{Convert.ToBase64String(server)}";
        }
        finally { CryptographicOperations.ZeroMemory(salted); CryptographicOperations.ZeroMemory(client); CryptographicOperations.ZeroMemory(server); }
    }
}
