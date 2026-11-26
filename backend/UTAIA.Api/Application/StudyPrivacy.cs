using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Utaia.Application;

public sealed class StudyPrivacy(IDataProtectionProvider provider)
{
    private readonly IDataProtector address = provider.CreateProtector("UTAIA.StudyAddress.v1");
    private readonly IDataProtector mailbox = provider.CreateProtector("UTAIA.StudyMailbox.v1");
    private readonly IDataProtector approvedPdf = provider.CreateProtector("UTAIA.ApprovedPlanPdf.v1");
    private readonly ITimeLimitedDataProtector preview = provider.CreateProtector("UTAIA.StudyMailPreview.v1").ToTimeLimitedDataProtector();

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
    public string ProtectPdf(byte[] value) => approvedPdf.Protect(Convert.ToBase64String(value));
    public byte[] ReadPdf(string value) => Convert.FromBase64String(approvedPdf.Unprotect(value));
    public string ConfirmMail(string value) => preview.Protect(value,TimeSpan.FromMinutes(12));
    public string ReadConfirmation(string value) => Unprotect(preview,value);

    private static string Unprotect(IDataProtector protector,string value)
    {
        if(value.Length==0)return "";
        try { return protector.Unprotect(value); }
        catch(CryptographicException) { return ""; }
    }
}
