using System.Security.Cryptography;
using System.Text;

namespace TraceLinq.Data.Security;

/// <summary>
/// RFC 6238 TOTP (HMAC-SHA1, 6 digits, 30-second step) - the same algorithm Google Authenticator,
/// Authy and most other authenticator apps use, so any of them can scan the enrolment QR code.
/// </summary>
public static class Totp
{
    private const int DigitCount = 6;
    private const int StepSeconds = 30;
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>A fresh 160-bit secret, Base32-encoded - what the QR code and the manual-entry box show.</summary>
    public static string GenerateSecret() => Base32Encode(RandomNumberGenerator.GetBytes(20));

    /// <summary>
    /// The otpauth:// URI to render as a QR code. <paramref name="issuer"/> and <paramref name="account"/>
    /// are only labels the authenticator app displays; they are not sent anywhere else.
    /// </summary>
    public static string BuildUri(string issuer, string account, string base32Secret) =>
        "otpauth://totp/" + Uri.EscapeDataString(issuer) + ":" + Uri.EscapeDataString(account)
        + "?secret=" + base32Secret + "&issuer=" + Uri.EscapeDataString(issuer)
        + "&algorithm=SHA1&digits=" + DigitCount + "&period=" + StepSeconds;

    /// <summary>
    /// The exact code for this instant's 30-second step, the same thing an authenticator app would
    /// be showing right now. No tolerance window - for tests and for anything that needs the single
    /// current code rather than checking one a user typed in.
    /// </summary>
    public static string CurrentCode(string base32Secret, DateTimeOffset at) =>
        ComputeCode(Base32Decode(base32Secret), at.ToUnixTimeSeconds() / StepSeconds);

    /// <summary>
    /// True if <paramref name="code"/> is valid for the current 30-second step, the one before, or
    /// the one after (tolerates ordinary clock drift between the phone and the server).
    /// </summary>
    public static bool Verify(string base32Secret, string? code, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(code) || code.Length != DigitCount || !code.All(char.IsDigit))
            return false;

        byte[] key;
        try { key = Base32Decode(base32Secret); }
        catch (FormatException) { return false; }

        var counter = now.ToUnixTimeSeconds() / StepSeconds;
        var codeBytes = Encoding.ASCII.GetBytes(code);
        var ok = false;
        for (var delta = -1; delta <= 1; delta++)
        {
            var expected = Encoding.ASCII.GetBytes(ComputeCode(key, counter + delta));
            // Checks every step even after a match, so a wrong code takes the same time as a right one.
            ok |= CryptographicOperations.FixedTimeEquals(expected, codeBytes);
        }
        return ok;
    }

    private static string ComputeCode(byte[] key, long counter)
    {
        var counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian) Array.Reverse(counterBytes);

        var hash = HMACSHA1.HashData(key, counterBytes);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    private static string Base32Encode(byte[] data)
    {
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bitsLeft = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bitsLeft += 8;
            while (bitsLeft >= 5)
            {
                sb.Append(Base32Alphabet[(buffer >> (bitsLeft - 5)) & 31]);
                bitsLeft -= 5;
            }
        }
        if (bitsLeft > 0)
            sb.Append(Base32Alphabet[(buffer << (5 - bitsLeft)) & 31]);
        return sb.ToString();
    }

    private static byte[] Base32Decode(string base32)
    {
        var clean = base32.Trim().TrimEnd('=').ToUpperInvariant();
        var bytes = new List<byte>(clean.Length * 5 / 8);
        int buffer = 0, bitsLeft = 0;
        foreach (var c in clean)
        {
            var value = Base32Alphabet.IndexOf(c);
            if (value < 0) throw new FormatException("Not a Base32 character.");
            buffer = (buffer << 5) | value;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                bytes.Add((byte)(buffer >> (bitsLeft - 8)));
                bitsLeft -= 8;
            }
        }
        return bytes.ToArray();
    }
}
