using System.Security.Cryptography;

namespace BarberLoyalty.Web.Services;

// The random text of the codes on the counter screen.
public static class VisitCodes
{
    // No characters that look alike (0/O, 1/I). Capitals only, because the database ignores case.
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public const int QrLength = 26; // 130 random bits

    public const int BackupLength = 6;

    public static string New(int length) => RandomNumberGenerator.GetString(Alphabet, length);
}

// Makes the short codes that a customer can type. It is an interface so that a test can make it
// give out the same one twice.
public interface IBackupCodeGenerator
{
    string Next();
}

public sealed class RandomBackupCodeGenerator : IBackupCodeGenerator
{
    public string Next() => VisitCodes.New(VisitCodes.BackupLength);
}
