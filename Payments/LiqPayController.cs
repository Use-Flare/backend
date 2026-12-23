using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

[ApiController, Route("payments")]
public class LiqPayController(IConfiguration config) : ControllerBase
{
    [HttpPost("callback"), EnableRateLimiting("limited"), RequestSizeLimit(65536)]
    [Consumes("application/x-www-form-urlencoded")]
    public ActionResult<Receipt> Callback([FromForm] string data, [FromForm] string signature)
    {
        var key = config.Need("LIQPAY_KEY");
        var expected = SHA3_256.HashData(Encoding.UTF8.GetBytes(key + data + key));
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(expected, Convert.FromBase64String(signature)))
                return Unauthorized();
            using var json = JsonDocument.Parse(Convert.FromBase64String(data));
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("order_id", out var order) || order.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String)
                return BadRequest();
            return new Receipt(true, order.GetString()!, status.GetString()!);
        }
        catch (FormatException) { return BadRequest(); }
        catch (JsonException) { return BadRequest(); }
    }
}
public record Receipt(bool SignatureValid, string OrderId, string Status);
