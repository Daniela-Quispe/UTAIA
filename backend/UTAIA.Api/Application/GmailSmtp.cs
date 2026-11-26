using System.Net.Sockets;
using System.Text.RegularExpressions;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Utaia.Application;

public sealed class GmailSettings(IConfiguration config)
{
    public const string Host = "smtp.gmail.com", SenderName = "UTAIA – Asistencia Académica";
    public const int Port = 587;
    public string Sender { get; } = StudyPrivacy.NormalizeAddress(config["UTAIA_SMTP_USER"] ?? "");
    internal string Password { get; } = (config["UTAIA_SMTP_APP_PASSWORD"] ?? "").Replace(" ", "");
    public string TestTo { get; } = StudyPrivacy.NormalizeAddress(config["UTAIA_SMTP_TEST_TO"] ?? "");
    public bool Requested { get; } = string.Equals(config["UTAIA_MAIL_MODE"], "smtp", StringComparison.OrdinalIgnoreCase);
    public bool Authorized { get; } = config["UTAIA_SMTP_ENABLE_REAL"] == "1";
    public bool Ready => Sender.Length > 0 && Password is { Length: 16 };
    public bool Enabled => Requested && Authorized && Ready;
    public string Mode => Enabled ? "SMTP" : "Simulado";
    public bool InstitutionalBrand { get; } = config["UTAIA_MAIL_UTA_BRAND"] == "1";
}

public sealed record MailResult(string Status,string Detail)
{
    public const string Failed="Fallido", Unknown="Incierto", Accepted="Aceptado SMTP", Connected="Conectado";
}

public interface IGmailSmtp
{
    Task<MailResult> Verify(CancellationToken ct);
    Task<MailResult> Send(StudyMail mail,CancellationToken ct);
}

public sealed class GmailSmtp(GmailSettings settings) : IGmailSmtp
{
    public Task<MailResult> Verify(CancellationToken ct)=>Run(null,ct);
    public Task<MailResult> Send(StudyMail mail,CancellationToken ct)=>Run(mail,ct);

    private async Task<MailResult> Run(StudyMail? mail,CancellationToken ct)
    {
        if(!settings.Ready)return new(MailResult.Failed,"Configura la cuenta de Gmail y su contraseña de aplicación.");
        if(mail!=null&&!settings.Enabled)return new(MailResult.Failed,"El envío real está desactivado.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(35));
        using var client=new SmtpClient {Timeout=20000};
        var submitting=false;
        try
        {
            await client.ConnectAsync(GmailSettings.Host,GmailSettings.Port,SecureSocketOptions.StartTls,timeout.Token);
            await client.AuthenticateAsync(settings.Sender,settings.Password,timeout.Token);
            if(mail==null)return new(MailResult.Connected,"Gmail autenticó la cuenta mediante STARTTLS. La comprobación no realizó un envío.");
            using var message=Message(mail,settings.Sender);
            submitting=true;
            var reply=await client.SendAsync(message,timeout.Token);
            var queue=Regex.Match(reply,@"\b([a-zA-Z0-9-]{8,150})\s+-\s+gsmtp\s*$");
            return new(MailResult.Accepted,"Gmail aceptó el mensaje. La entrega al destinatario no está confirmada."+
                (queue.Success?" Referencia SMTP "+queue.Groups[1].Value+".":""));
        }
        catch(MailKit.Security.AuthenticationException)
        {
            return submitting?Uncertain():new(MailResult.Failed,"Gmail rechazó la autenticación. Comprueba la cuenta y la contraseña de aplicación.");
        }
        catch(SmtpCommandException error) when((int)error.StatusCode is >=400 and <600)
        {
            if(error.Message.Contains("quota",StringComparison.OrdinalIgnoreCase)||
                error.Message.Contains("sending limit",StringComparison.OrdinalIgnoreCase))
                return new(MailResult.Failed,"Gmail rechazó el mensaje por un límite de envío. Revisa la cuota y reintenta después.");
            return Rejected((int)error.StatusCode,error.ErrorCode);
        }
        catch(Exception error) when(error is SocketException or IOException or SslHandshakeException or SmtpProtocolException
            or SmtpCommandException or OperationCanceledException or ServiceNotConnectedException or ServiceNotAuthenticatedException
            or FormatException or NotSupportedException)
        {
            return submitting?Uncertain():new(MailResult.Failed,
                error is SslHandshakeException or NotSupportedException?"No se pudo establecer STARTTLS con Gmail.":
                "No se pudo conectar a Gmail. Comprueba la conexión y la salida SMTP por el puerto 587.");
        }
    }

    public static MailResult Uncertain()=>new(MailResult.Unknown,
        "No se pudo confirmar si Gmail aceptó el mensaje. Consulta el buzón del remitente antes de tomar otra acción.");

    public static MailResult Rejected(int code,SmtpErrorCode error)=>new(MailResult.Failed,code switch
    {
        421 or 450 or 451 or 452 or 454 or 455=>"Gmail indicó indisponibilidad temporal o un límite de envío. Puedes reintentar más tarde.",
        530 or 534 or 535=>"Gmail rechazó la autenticación. Comprueba la cuenta y la contraseña de aplicación.",
        552=>"Gmail rechazó el mensaje por un límite del servicio. Revisa el tamaño y las cuotas antes de reintentar.",
        _ when error==SmtpErrorCode.RecipientNotAccepted=>"Gmail rechazó la dirección del estudiante. Verifica el correo en Moodle.",
        _=>"Gmail rechazó el mensaje. Comprueba los requisitos del remitente antes de reintentar."
    });

    public static MimeMessage Message(StudyMail mail,string sender)
    {
        var message=new MimeMessage {Subject=mail.Subject,MessageId=mail.MessageId};
        message.From.Add(new MailboxAddress(GmailSettings.SenderName,sender));
        message.To.Add(MailboxAddress.Parse(mail.To));
        var body=new BodyBuilder {TextBody=mail.Body,HtmlBody=mail.Html};
        if(mail.Attachment.Length>0)
            body.Attachments.Add(mail.Filename,Convert.FromBase64String(mail.Attachment),new ContentType("application","pdf"));
        message.Body=body.ToMessageBody();
        return message;
    }
}
