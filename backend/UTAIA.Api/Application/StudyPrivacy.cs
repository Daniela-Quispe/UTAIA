using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Utaia.Application;

public sealed class StudyPrivacy(IDataProtectionProvider provider)
{
    private readonly IDataProtector address = provider.CreateProtector("UTAIA.StudyAddress.v1");
    private readonly IDataProtector mailbox = provider.CreateProtector("UTAIA.StudyMailbox.v1");

    public static string NormalizeAddress(string value)
    {
        value = value.Trim();
        return value.Length is > 0 and <= 254 && MailAddress.TryCreate(value, out var mail) &&
            mail.Address.Equals(value, StringComparison.Ordinal) && mail.Host.Contains('.') ? value : "";
    }

    public string ProtectAddress(string value) => address.Protect(value);
    public string ReadAddress(string value) => Unprotect(address,value);
    public string ProtectMailbox(string value) => mailbox.Protect(value);
    public string ReadMailbox(string value) => Unprotect(mailbox,value);

    private static string Unprotect(IDataProtector protector,string value)
    {
        if(value.Length==0)return "";
        try { return protector.Unprotect(value); }
        catch(CryptographicException) { return ""; }
    }
}
