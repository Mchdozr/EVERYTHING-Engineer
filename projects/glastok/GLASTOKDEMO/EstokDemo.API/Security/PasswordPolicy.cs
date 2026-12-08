namespace EstokDemo.API.Security;

/// <summary>
/// Şifre karmaşıklık politikasının tek noktadan uygulanması.
/// AdminInitializationService, UsersController.Create, UsersController.ChangePassword
/// hepsi aynı kuralı kullanmalı.
/// </summary>
public static class PasswordPolicy
{
    public const int MinimumLength = 8;

    public const string ComplexityMessage =
        "Şifre en az 8 karakter olmalı ve büyük harf, küçük harf, rakam ve özel karakter içermeli.";

    public static bool IsComplex(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinimumLength)
            return false;

        return password.Any(char.IsUpper)
            && password.Any(char.IsLower)
            && password.Any(char.IsDigit)
            && password.Any(c => !char.IsLetterOrDigit(c));
    }
}
