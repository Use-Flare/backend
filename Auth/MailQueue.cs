using RabbitMQ.Client;
using System.Text.Json;

public class MailQueue(IConfiguration config, ILogger<MailQueue> logger)
{
    public bool Publish(string email, bool reset, string token)
    {
        try
        {
            var factory = new ConnectionFactory { HostName = config.Need("MQ_HOST"),
                UserName = config.Need("MQ_USER"), Password = config.Need("MQ_PASS") };
            using var connection = factory.CreateConnection();
            using var channel = connection.CreateModel();
            channel.QueueDeclare("mail", true, false, false, null);
            channel.ConfirmSelect();
            var action = reset ? "reset" : "confirm";
            var link = config.Need("PUBLIC_URL").TrimEnd('/') + "/#" + action + "=" + token;
            var letter = new Letter(Guid.NewGuid(), email, reset ? "Reset password" : "Confirm email", link);
            var props = channel.CreateBasicProperties();
            props.Persistent = true;
            props.Expiration = reset ? "1200000" : "3600000";
            channel.BasicPublish("", "mail", props, JsonSerializer.SerializeToUtf8Bytes(letter));
            channel.WaitForConfirmsOrDie(TimeSpan.FromSeconds(5));
            return true;
        }
        catch
        {
            logger.LogWarning("Cannot enqueue email");
            return false;
        }
    }
}
