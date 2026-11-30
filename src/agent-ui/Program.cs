using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using Sentinela.Contracts;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new AgentStatusForm());
    }
}

internal sealed class AgentStatusForm : Form
{
    private readonly Dictionary<string, Label> values = new();
    private readonly Label message = new() { AutoSize = true, ForeColor = Color.FromArgb(148, 163, 184) };
    private readonly Button refresh = new() { Text = "Atualizar informações", AutoSize = true };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 5000 };
    private bool busy;

    public AgentStatusForm()
    {
        Text = "Sentinela Agent";
        MinimumSize = new Size(450, 415);
        Size = new Size(500, 460);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(11, 18, 32);
        ForeColor = Color.FromArgb(229, 237, 247);
        Font = new Font("Segoe UI", 10);

        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(22),
            ColumnCount = 2, RowCount = 0 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 142));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var title = new Label { Text = "SENTINELA", AutoSize = true, ForeColor = Color.FromArgb(34, 214, 160),
            Font = new Font("Segoe UI", 17, FontStyle.Bold), Margin = new Padding(0, 0, 0, 14) };
        using var artwork = typeof(AgentStatusForm).Assembly.GetManifestResourceStream("Sentinela.Brand.Symbol")!;
        using var original = new Bitmap(artwork);
        var logo = new Bitmap(original);
        var brand = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        brand.Controls.Add(new PictureBox { Image = logo, Size = new Size(38, 38), SizeMode = PictureBoxSizeMode.Zoom });
        brand.Controls.Add(title);
        panel.Controls.Add(brand, 0, panel.RowCount++);
        panel.SetColumnSpan(brand, 2);
        foreach (var field in new[] { "Patrimônio", "Setor", "Hostname", "IP principal", "Configuração IP", "Comunicação", "Última sincronização", "Versão do agente" })
        {
            var row = panel.RowCount++;
            panel.Controls.Add(new Label { Text = field, AutoSize = true, Margin = new Padding(0, 5, 0, 5) }, 0, row);
            var label = new Label { Text = "—", AutoSize = true, Margin = new Padding(0, 5, 0, 5) };
            values[field] = label;
            panel.Controls.Add(label, 1, row);
        }
        refresh.Margin = new Padding(0, 14, 0, 6);
        refresh.ForeColor = Color.FromArgb(11, 18, 32);
        refresh.BackColor = Color.FromArgb(56, 189, 248);
        panel.Controls.Add(refresh, 0, panel.RowCount++);
        panel.SetColumnSpan(refresh, 2);
        panel.Controls.Add(message, 0, panel.RowCount++);
        panel.SetColumnSpan(message, 2);
        Controls.Add(panel);
        refresh.Click += async (_, _) => await UpdateAsync(true);
        timer.Tick += async (_, _) => await UpdateAsync(false);
        Shown += async (_, _) => { timer.Start(); await UpdateAsync(false); };
        FormClosed += (_, _) => { timer.Dispose(); logo.Dispose(); };
    }

    private async Task UpdateAsync(bool request)
    {
        if (busy) return;
        busy = true;
        refresh.Enabled = false;
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await using var pipe = new NamedPipeClientStream(".", AgentProtocol.PipeName, PipeDirection.InOut,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(deadline.Token);
            await pipe.WriteAsync(new byte[] { request ? AgentProtocol.Refresh : AgentProtocol.ReadStatus }, deadline.Token);
            var response = await JsonSerializer.DeserializeAsync<LocalAgentReply>(pipe, cancellationToken: deadline.Token);
            if (IsDisposed) return;
            var status = response?.Status;
            values["Patrimônio"].Text = status?.Code ?? "—";
            values["Setor"].Text = status?.Sector ?? "—";
            values["Hostname"].Text = status?.Hostname ?? "—";
            values["IP principal"].Text = status?.PrimaryAddress ?? "—";
            values["Configuração IP"].Text = status?.Dhcp switch { true => "DHCP", false => "Manual", _ => "—" };
            values["Comunicação"].Text = status?.Communication switch
            {
                "online" => "Conectado", "unavailable" => "Servidor indisponível",
                "denied" => "Acesso não autorizado", _ => "Conectando"
            };
            values["Última sincronização"].Text = status?.LastSyncAt?.ToLocalTime().ToString("g") ?? "—";
            values["Versão do agente"].Text = status?.Version ?? "—";
            if (request) message.Text = response?.RefreshQueued == true ? "Atualização solicitada." : "Aguarde para solicitar novamente.";
            else if (message.Text == "Serviço do agente indisponível.") message.Text = "";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OperationCanceledException or JsonException)
        {
            if (!IsDisposed)
            {
                values["Comunicação"].Text = "Serviço indisponível";
                message.Text = "Serviço do agente indisponível.";
            }
        }
        finally
        {
            busy = false;
            if (!IsDisposed) refresh.Enabled = true;
        }
    }
}
