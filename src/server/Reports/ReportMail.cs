using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using MimeKit.Utils;

namespace Sentinela.Server.Reports;

internal sealed record DeliveryPacket(Guid AttemptId, Guid DeliveryId, string Recipient, DateOnly Start, DateOnly End,
    List<ReportFile> Files);
internal sealed record MailOutcome(string State, string? MessageId, string Detail);

internal sealed class ReportMail(IConfiguration config, IHostEnvironment host)
{
    public async Task<MailOutcome> SendAsync(DeliveryPacket delivery, CancellationToken stoppingToken)
    {
        var pickup = host.IsDevelopment() || host.IsEnvironment("Testing") ? config["Reports:PickupDirectory"] : null;
        var from = !string.IsNullOrWhiteSpace(pickup) ? "sentinela@example.test" : config["Reports:Smtp:From"];
        var smtpHost = config["Reports:Smtp:Host"];
        if (string.IsNullOrWhiteSpace(pickup) && (string.IsNullOrWhiteSpace(smtpHost) ||
            !Sentinela.Server.Identity.IdentityPolicy.ValidEmail(from)))
            return new("failed", null, "Canal SMTP de relatórios sem configuração.");

        var attempted = false;
        string? messageId = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(35));
        var cancellation = timeout.Token;
        try
        {
            using var mail = new MimeMessage();
            messageId = MimeUtils.GenerateMessageId();
            mail.MessageId = messageId;
            mail.From.Add(MailboxAddress.Parse(from!));
            mail.To.Add(MailboxAddress.Parse(delivery.Recipient));
            mail.Subject = $"Sentinela — relatório de {delivery.Start:dd/MM/yyyy} a {delivery.End.AddDays(-1):dd/MM/yyyy}";
            var body = new BodyBuilder
            {
                TextBody = "Segue o relatório do Sentinela para o período indicado. Consulte as notas de cobertura no documento."
            };
            foreach (var file in delivery.Files)
                body.Attachments.Add(ReportModule.Filename(file.ReportId, file.Format), file.Bytes, ContentType.Parse(ReportModule.ContentType(file.Format)));
            mail.Body = body.ToMessageBody();

            if (!string.IsNullOrWhiteSpace(pickup))
            {
                Directory.CreateDirectory(pickup);
                var path = Path.Combine(pickup, delivery.AttemptId.ToString("N"));
                await mail.WriteToAsync(path + ".tmp", cancellation);
                File.Move(path + ".tmp", path + ".eml");
                return new("simulated", null, "Mensagem gravada na caixa local de teste.");
            }

            using var client = new SmtpClient();
            var port = config.GetValue("Reports:Smtp:Port", 587);
            await client.ConnectAsync(smtpHost!, port,
                port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, cancellation);
            if (config["Reports:Smtp:Username"] is { Length: > 0 } username)
                await client.AuthenticateAsync(username, config["Reports:Smtp:Password"] ??
                    throw new InvalidOperationException("SMTP exige credencial."), cancellation);
            attempted = true;
            var result = await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(mail), cancellation);
            return result.AcceptedRecipients.Count > 0
                ? new("accepted", messageId, "O provedor aceitou a mensagem.")
                : new("failed", messageId, "O provedor rejeitou o destinatário.");
        }
        catch (SmtpCommandException error) when ((int)error.StatusCode is >= 400 and <= 599)
        {
            return new("failed", messageId, "O provedor retornou uma rejeição SMTP explícita.");
        }
        catch (Exception error) when (!stoppingToken.IsCancellationRequested)
        {
            return attempted ? new("unknown", messageId, $"Resposta do provedor inconclusiva ({error.GetType().Name}).")
                : new("failed", null, $"Falha antes da transmissão ({error.GetType().Name}).");
        }
    }
}
