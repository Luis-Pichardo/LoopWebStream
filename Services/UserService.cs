using LoopWebStream.Models;
using System.Security.Cryptography;
using System.Text.Json;

namespace LoopWebStream.Services
{
    public class UserService
    {
        private readonly string _registersFile = "registers.json";
        private readonly object _lock = new();

        // ── Persistencia ──────────────────────────────────────────────

        private UserStore Load()
        {
            lock (_lock)
            {
                if (!File.Exists(_registersFile))
                    return new UserStore();

                var json = File.ReadAllText(_registersFile);
                return JsonSerializer.Deserialize<UserStore>(json) ?? new UserStore();
            }
        }

        private void Save(UserStore store)
        {
            lock (_lock)
            {
                var json = JsonSerializer.Serialize(store, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_registersFile, json);
            }
        }

        // ── Hashing ───────────────────────────────────────────────────

        private static byte[] GenerateSalt()
            => RandomNumberGenerator.GetBytes(16);

        private static string HashPassword(string password, byte[] salt)
        {
            using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, 100_000, HashAlgorithmName.SHA256);
            return Convert.ToBase64String(pbkdf2.GetBytes(32));
        }

        public static bool VerifyPassword(string password, string storedHash, string storedSalt)
        {
            var salt = Convert.FromBase64String(storedSalt);
            var hash = HashPassword(password, salt);
            return hash == storedHash;
        }

        // ── Registro ──────────────────────────────────────────────────

        public (bool success, string error) Register(
            string username, string firstName, string lastName,
            string email, string password)
        {
            var store = Load();

            if (store.Users.Any(u => u.Username.Equals(username, StringComparison.OrdinalIgnoreCase)))
                return (false, "El nombre de usuario ya está en uso.");

            if (store.Users.Any(u => u.Email.Equals(email, StringComparison.OrdinalIgnoreCase)))
                return (false, "El correo electrónico ya está registrado.");

            var salt = GenerateSalt();
            var account = new UserAccount
            {
                Username  = username.Trim(),
                FirstName = firstName.Trim(),
                LastName  = lastName.Trim(),
                Email     = email.Trim().ToLowerInvariant(),
                PasswordHash = HashPassword(password, salt),
                Salt      = Convert.ToBase64String(salt),
                CreatedAt = DateTime.UtcNow
            };

            store.Users.Add(account);
            Save(store);
            return (true, string.Empty);
        }

        // ── Login ─────────────────────────────────────────────────────

        /// <summary>
        /// Valida con nombre de usuario O correo y contraseña.
        /// Devuelve el usuario si las credenciales son correctas, null si no.
        /// </summary>
        public UserAccount? Login(string usernameOrEmail, string password)
        {
            var store = Load();

            var user = store.Users.FirstOrDefault(u =>
                u.Username.Equals(usernameOrEmail, StringComparison.OrdinalIgnoreCase) ||
                u.Email.Equals(usernameOrEmail, StringComparison.OrdinalIgnoreCase));

            if (user is null) return null;
            if (!VerifyPassword(password, user.PasswordHash, user.Salt)) return null;

            return user;
        }
    }
}
