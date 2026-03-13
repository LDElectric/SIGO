using System;
using System.Security.Cryptography;
using System.Text;

namespace SIGO.Core.Utilities
{
    /// <summary>
    /// Utilitário para hash e verificação de senhas
    /// </summary>
    public static class PasswordHelper
    {
        private const string Pbkdf2Prefix = "PBKDF2";
        private const int SaltSize = 16;
        private const int HashSize = 32;
        private const int Pbkdf2Iterations = 120000;

        /// <summary>
        /// Gera hash PBKDF2 de uma senha
        /// </summary>
        public static string HashPassword(string password)
        {
            if (string.IsNullOrWhiteSpace(password))
                throw new ArgumentException("Senha não pode ser vazia", nameof(password));

            var salt = RandomNumberGenerator.GetBytes(SaltSize);
            using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256);
            var hash = pbkdf2.GetBytes(HashSize);

            return $"{Pbkdf2Prefix}${Pbkdf2Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
        }

        /// <summary>
        /// Verifica se a senha corresponde ao hash
        /// </summary>
        public static bool VerifyPassword(string password, string hash)
        {
            if (string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(hash))
                return false;

            if (hash.StartsWith($"{Pbkdf2Prefix}$", StringComparison.Ordinal))
            {
                return VerifyPbkdf2(password, hash);
            }

            // Compatibilidade com hash legado SHA256 (sem salt)
            var legacyHash = HashPasswordLegacy(password);
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(legacyHash),
                Encoding.UTF8.GetBytes(hash)
            );
        }

        /// <summary>
        /// Gera uma senha temporária aleatória
        /// </summary>
        public static string GenerateTemporaryPassword(int length = 8)
        {
            if (length < 8) length = 8;
            if (length > 32) length = 32;

            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // Sem caracteres ambíguos
            var randomBytes = RandomNumberGenerator.GetBytes(length);
            var password = new char[length];

            for (int i = 0; i < length; i++)
            {
                password[i] = alphabet[randomBytes[i] % alphabet.Length];
            }

            return new string(password);
        }

        private static bool VerifyPbkdf2(string password, string stored)
        {
            var parts = stored.Split('$');
            if (parts.Length != 4 || !int.TryParse(parts[1], out var iterations) || iterations <= 0)
            {
                return false;
            }

            try
            {
                var salt = Convert.FromBase64String(parts[2]);
                var expectedHash = Convert.FromBase64String(parts[3]);
                using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256);
                var computedHash = pbkdf2.GetBytes(expectedHash.Length);
                return CryptographicOperations.FixedTimeEquals(computedHash, expectedHash);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private static string HashPasswordLegacy(string password)
        {
            using var sha256 = SHA256.Create();
            var hashedBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
            return Convert.ToBase64String(hashedBytes);
        }
    }
}
