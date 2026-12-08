using Microsoft.AspNetCore.DataProtection;

namespace EstokDemo.Infrastructure.EInvoice.Security;

public interface ICredentialProtector
{
    string Protect(string plainText);
    string Unprotect(string protectedText);
}

public class CredentialProtector : ICredentialProtector
{
    private readonly IDataProtector _protector;

    public CredentialProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("EstokDemo.EInvoice.Credentials");
    }

    public string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return plainText;
        return _protector.Protect(plainText);
    }

    public string Unprotect(string protectedText)
    {
        if (string.IsNullOrEmpty(protectedText)) return protectedText;
        return _protector.Unprotect(protectedText);
    }
}
