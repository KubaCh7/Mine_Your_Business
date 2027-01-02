using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Who is the admin: one person, whoever has the private key that belongs to the public key below.
    // The public key can only check a signature, not make one, so everybody may read it. THE PRIVATE KEY MUST NEVER GET
    // INTO THIS REPOSITORY, a log, a commit or the command line. It lies in a file on the admin's computer (Stored).
    // When it is lost or stolen: make a new pair, put the new Modulus here and release a new version.
    //
    // The host asks a question that is new in every game, the admin's computer signs it together with its own client id
    // and the code of the game (Sign), and the host checks that (Check). So an answer is worth nothing for another
    // player, and nothing in another internet game, also when a dishonest host passes questions on.
    public static class AdminKey
    {
        private const string Modulus = "lVUTz/1ZJc+iUav2Y+yjzpyBYaqM7rW/JrpfC3ztpJbbe0xt9NqUBEKzFzW+w/ScXRW7fNJrCYf6xZjl0EacKBQ/riwgkKtA1NSFaw6lTz+kYt11FhkXY5LOAfJRiOlyw9SMqvxE5rhZ9iV/hBrjCFi1LRi1nC2/A2G+pOqRTBPAzmfWeA8SFHCBta3tAJxwTu644AZP7EhtmhlEM+qY0sZr66vrNy/Xs8Se6DGtgRbjdEOkCg6h+btN8sI3e1RQNbaibFyVStTtRF8XuErkEOINTUj/xzurGSNWH6VKiB+pIa4BFizdMsL9mcN223ZzfQbiRYkM+1b4oNJOY55a4w==";
        private const string Exponent = "AQAB";
        private const string FileName = "admin.key";
        private const string Argument = "-adminkeyfile";   // for tests: another file with the key, for this one run
        private const int Longest = 8192;

        private static string key;
        private static bool read;

        private static string Stored => Path.Combine(Application.persistentDataPath, FileName);

        public static bool Have
        {
            get
            {
                if (read) return key != null;
                read = true;
                string[] args = Environment.GetCommandLineArgs();
                int at = Array.IndexOf(args, Argument);
                key = FromFile(at >= 0 && at + 1 < args.Length ? args[at + 1] : Stored);
                return key != null;
            }
        }

        private static string FromFile(string path)
        {
            try
            {
                return File.Exists(path) ? Right(File.ReadAllText(path)) : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Debug.LogWarning("Admin: the file with the key cannot be read");
                return null;
            }
        }

        // True when that text is the private key. Then it is remembered on this computer.
        public static bool Take(string text)
        {
            string found = Right(text);
            if (found == null) return false;
            key = found;
            read = true;
            try
            {
                File.WriteAllText(Stored, found);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning("Admin: the key cannot be stored, it counts until the game is closed");
            }
            return true;
        }

        // What the admin with that client id answers to the question of the host. "" without the key.
        public static string Sign(ulong question, ulong clientId, string game)
        {
            if (!Have) return "";
            using var rsa = Load(key);
            return Convert.ToBase64String(rsa.SignData(Words(question, clientId, game), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        }

        // Anybody can send anything here.
        public static bool Check(string answer, ulong question, ulong clientId, string game)
        {
            if (string.IsNullOrEmpty(answer) || question == 0) return false;
            try
            {
                using var rsa = new RSACryptoServiceProvider { PersistKeyInCsp = false };
                rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(Modulus), Exponent = Convert.FromBase64String(Exponent) });
                return rsa.VerifyData(Words(question, clientId, game), Convert.FromBase64String(answer), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
            catch (Exception e) when (e is FormatException or CryptographicException)
            {
                return false;
            }
        }

        private static byte[] Words(ulong question, ulong clientId, string game) => Encoding.UTF8.GetBytes(
            "MineYourBusiness admin:" + question.ToString(CultureInfo.InvariantCulture) + ":" + clientId.ToString(CultureInfo.InvariantCulture) + ":" + game);

        private static RSACryptoServiceProvider Load(string xml)
        {
            var rsa = new RSACryptoServiceProvider { PersistKeyInCsp = false };
            rsa.FromXmlString(xml);
            return rsa;
        }

        // The text when it is the private half of the key above, otherwise null.
        private static string Right(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > Longest) return null;
            text = text.Trim().TrimStart('\uFEFF');
            if (!text.StartsWith("<RSAKeyValue>", StringComparison.Ordinal)) return null;
            try
            {
                using var rsa = Load(text);
                if (rsa.PublicOnly || Convert.ToBase64String(rsa.ExportParameters(false).Modulus) != Modulus) return null;
                // A key that is damaged in its private half shows only here.
                string answer = Convert.ToBase64String(rsa.SignData(Words(1, 0, ""), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                return Check(answer, 1, 0, "") ? text : null;
            }
            catch (Exception)
            {
                // Whatever is wrong with it, it is not the key. Its text must not reach the log.
                return null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            key = null;
            read = false;
        }
    }
}
