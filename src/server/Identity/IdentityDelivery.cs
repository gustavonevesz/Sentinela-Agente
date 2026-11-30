using System.Text.Json;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Sentinela.Server.Identity;

internal sealed class IdentityDelivery(
    IConfiguration configuration, IHostEnvironment environment, ILogger<IdentityDelivery> logger)
{
    private string? Pickup => environment.IsDevelopment() || environment.IsEnvironment("Testing")
        ? configuration["Identity:PickupDirectory"] : null;
    private string? SmtpHost => configuration["Identity:Smtp:Host"];
    private string? SmtpFrom => configuration["Identity:Smtp:From"];

    public bool Available(string kind) => !string.IsNullOrWhiteSpace(Pickup)
        || (kind != IdentityPolicy.Phone && !string.IsNullOrWhiteSpace(SmtpHost) && IdentityPolicy.ValidEmail(SmtpFrom));

    public async Task SendAsync(Delivery delivery, CancellationToken stoppingToken)
    {
        if (!Available(delivery.Kind))
        {
            logger.LogWarning("Canal de identidade indisponível para {Kind}", delivery.Kind);
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var cancellation = timeout.Token;
        try
        {
            if (!string.IsNullOrWhiteSpace(Pickup))
            {
                Directory.CreateDirectory(Pickup);
                var path = Path.Combine(Pickup, Guid.NewGuid().ToString("N"));
                await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(delivery), cancellation);
                File.Move(path + ".tmp", path + ".json");
                return;
            }

            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(SmtpFrom!));
            message.To.Add(MailboxAddress.Parse(delivery.Destination));
            message.Subject = delivery.Kind switch
            {
                IdentityPolicy.Recovery => "Sentinela — recuperação de acesso",
                IdentityPolicy.Email => "Sentinela — confirmação de e-mail",
                _ => "Sentinela — alteração de segurança"
            };
            message.Body = new TextPart("plain")
            {
                Text = string.IsNullOrEmpty(delivery.Token)
                    ? "Uma configuração de segurança da sua conta Sentinela foi alterada. Se não reconhece a alteração, contate a equipe de TI."
                    : $"Use este código na tela correspondente do Sentinela:\n{delivery.Token}\n\nO código expira em 20 minutos."
            };

            using var smtp = new SmtpClient();
            var port = configuration.GetValue<int?>("Identity:Smtp:Port") ?? 587;
            var tls = port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
            await smtp.ConnectAsync(SmtpHost!, port, tls, cancellation);
            var username = configuration["Identity:Smtp:Username"];
            if (!string.IsNullOrEmpty(username))
            {
                var password = configuration["Identity:Smtp:Password"]
                    ?? throw new InvalidOperationException("Credencial SMTP não configurada.");
                await smtp.AuthenticateAsync(username, password, cancellation);
            }
            await smtp.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), cancellation);
            await smtp.DisconnectAsync(true, cancellation);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning("Falha na entrega de identidade {Kind} ({ErrorType})",
                delivery.Kind, exception.GetType().Name);
        }
    }
}
