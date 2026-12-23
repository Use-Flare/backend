using RabbitMQ.Client;
using System.Text.Json;
using Serilog;

var b = WebApplication.CreateBuilder(args);
b.Host.UseSerilog((_, log) => log.MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Fatal)
    .MinimumLevel.Override("System", Serilog.Events.LogEventLevel.Fatal).WriteTo.Console());
b.Services.AddHostedService<Worker>();
var app = b.Build();
app.MapGet("/health", () => "ok");
app.Run();

class Worker(IConfiguration config, ILogger<Worker> logger) : BackgroundService
{
    readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(10) };

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var factory = new ConnectionFactory { HostName = config.Need("MQ_HOST"),
                    UserName = config.Need("MQ_USER"), Password = config.Need("MQ_PASS") };
                using var connection = factory.CreateConnection();
                using var channel = connection.CreateModel();
                channel.QueueDeclare("mail", true, false, false, null);
                channel.QueueDeclare("mail.failed", true, false, false, null);
                channel.ConfirmSelect();
                while (!stop.IsCancellationRequested)
                {
                    var item = channel.BasicGet("mail", false);
                    if (item == null) { await Task.Delay(500, stop); continue; }
                    bool sent = false;
                    for (int attempt = 1; attempt <= 3; attempt++)
                    {
                        try
                        {
                            var letter = JsonSerializer.Deserialize<Letter>(item.Body.Span)!;
                            await Send(letter, stop);
                            sent = true;
                            break;
                        }
                        catch when (!stop.IsCancellationRequested)
                        {
                            logger.LogWarning("Email failed on attempt {Attempt}", attempt);
                            await Task.Delay(1000 * attempt, stop);
                        }
                    }
                    if (!sent)
                    {
                        channel.BasicPublish("", "mail.failed", item.BasicProperties, item.Body);
                        channel.WaitForConfirmsOrDie(TimeSpan.FromSeconds(5));
                    }
                    channel.BasicAck(item.DeliveryTag, false);
                }
            }
            catch when (!stop.IsCancellationRequested)
            {
                logger.LogWarning("Reconnecting to RabbitMQ");
                await Task.Delay(3000, stop);
            }
        }
    }

    async Task Send(Letter letter, CancellationToken stop)
    {
        if (config["MAIL_MODE"] == "local")
        {
            Directory.CreateDirectory("inbox");
            await File.WriteAllTextAsync($"inbox/{letter.Id}.txt",
                $"{letter.To}\n{letter.Subject}\n{letter.Link}", stop);
            return;
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
        request.Headers.Authorization = new("Bearer", config.Need("RESEND_KEY"));
        request.Headers.Add("Idempotency-Key", letter.Id.ToString());
        request.Content = JsonContent.Create(new { from = config.Need("MAIL_FROM"),
            to = new[] {letter.To}, subject = letter.Subject, text = letter.Link });
        using var response = await client.SendAsync(request, stop);
        response.EnsureSuccessStatusCode();
    }
}
