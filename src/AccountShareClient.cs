using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AshbyApp
{
    internal static class AccountShareClient
    {
        private const int KeyId = 1;

        private static string publicKeyXml;

        private static string GetPublicKeyXml()
        {
            if (publicKeyXml != null) return publicKeyXml;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("share_public_key.xml"))
            {
                if (s == null) throw new Exception("\u5ba2\u6237\u7aef\u7f3a\u5c11\u5206\u4eab\u516c\u94a5\u8d44\u6e90");
                using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                    publicKeyXml = r.ReadToEnd().Trim();
            }
            return publicKeyXml;
        }

        private static string Base64UrlEncode(byte[] data)
        {
            return Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        internal static string EncryptPayload(string payloadJson)
        {
            byte[] plain = Encoding.UTF8.GetBytes(payloadJson ?? "");
            byte flags = 0;
            byte[] keys = new byte[64];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(keys);
            byte[] encKey = new byte[32];
            byte[] macKey = new byte[32];
            Buffer.BlockCopy(keys, 0, encKey, 0, 32);
            Buffer.BlockCopy(keys, 32, macKey, 0, 32);

            byte[] iv = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(iv);

            byte[] cipher;
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = encKey;
                aes.IV = iv;
                using (ICryptoTransform enc = aes.CreateEncryptor())
                    cipher = enc.TransformFinalBlock(plain, 0, plain.Length);
            }

            byte[] rsaEnc;
            using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider())
            {
                rsa.FromXmlString(GetPublicKeyXml());
                rsaEnc = rsa.Encrypt(keys, true);
            }

            byte[] header = new byte[5];
            header[0] = flags;
            header[1] = (byte)(KeyId >> 24);
            header[2] = (byte)(KeyId >> 16);
            header[3] = (byte)(KeyId >> 8);
            header[4] = (byte)KeyId;

            int signedLen = 5 + rsaEnc.Length + iv.Length + cipher.Length;
            byte[] signed = new byte[signedLen];
            int p = 0;
            Buffer.BlockCopy(header, 0, signed, p, 5); p += 5;
            Buffer.BlockCopy(rsaEnc, 0, signed, p, rsaEnc.Length); p += rsaEnc.Length;
            Buffer.BlockCopy(iv, 0, signed, p, iv.Length); p += iv.Length;
            Buffer.BlockCopy(cipher, 0, signed, p, cipher.Length);

            byte[] mac;
            using (HMACSHA256 hmac = new HMACSHA256(macKey)) mac = hmac.ComputeHash(signed);

            int prefixLen = 5 + rsaEnc.Length + iv.Length;
            byte[] env = new byte[signedLen + mac.Length];
            Buffer.BlockCopy(signed, 0, env, 0, prefixLen);
            Buffer.BlockCopy(mac, 0, env, prefixLen, mac.Length);
            Buffer.BlockCopy(cipher, 0, env, prefixLen + mac.Length, cipher.Length);
            return "ASHBY1:" + Base64UrlEncode(env);
        }

        internal static string EncryptAccount(string token, string name)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["token"] = (token ?? "").Trim();
            payload["name"] = name ?? "";
            string json = new JavaScriptSerializer().Serialize(payload);
            return EncryptPayload(json);
        }
    }
}
