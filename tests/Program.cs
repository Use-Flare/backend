using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new Exception(name);
if (Env("MAIL_MODE") != "local") throw new Exception("Tests require MAIL_MODE=local");
var auth = Env("AUTH");
var media = Env("MEDIA");
var payments = Env("PAYMENTS");
var inbox = Env("INBOX");
Directory.CreateDirectory(inbox);
using var client = new HttpClient();
int passed = 0;

async Task<JsonElement> Check(string url, int expected, object body = null, string jwt = null, string range = null)
{
    using var req = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, url);
    if (jwt != null) req.Headers.Authorization = new("Bearer", jwt);
    if (range != null) req.Headers.Add("Range",range);
    if (body != null) req.Content = body as HttpContent ?? JsonContent.Create(body);
    using var r = await client.SendAsync(req);
    var bytes = await r.Content.ReadAsByteArrayAsync();
    if ((int)r.StatusCode != expected) throw new Exception($"{url} expected {expected}, got {(int)r.StatusCode}");
    if (expected == 206 && (bytes.Length != 100 || r.Content.Headers.ContentRange?.To != 99))
        throw new Exception("Invalid range");
    if (url.EndsWith("?preview=true") && (bytes.Length < 239000 || bytes.Length > 243000))
        throw new Exception("Expected 15 seconds at 128 kbps");
    Console.WriteLine($"PASS {++passed} {expected} {url}");
    if (r.Content.Headers.ContentType?.MediaType == "application/json" && bytes.Length > 0)
        return JsonSerializer.Deserialize<JsonElement>(bytes);
    return default;
}

async Task<string> Letter(string address, string action, string skip = "")
{
    for (int i=0; i<80; i++)
    {
        foreach (var path in Directory.GetFiles(inbox,"*.txt"))
        {
            var lines = await File.ReadAllLinesAsync(path);
            if (lines.Length != 3 || lines[0] != address || !lines[2].Contains("#"+action+"=")) continue;
            var token = lines[2].Split('=').Last();
            if (token.Length == 64 && token != skip) return token;
        }
        await Task.Delay(250);
    }
    throw new Exception("No mail for "+action);
}

foreach (var site in new[]{auth,media,payments})
{
    await Check(site+"/health",200);
    await Check(site+"/swagger/v1/swagger.json",200);
}
var api = auth + "/auth/";
var email = Guid.NewGuid()+"@example.org";
var password = "Test_12345";
var login = new {email,password};
await Check(api+"register",400,new {email,password,role="Admin"});
await Check(api+"register",400,new {email,password="bad"});
await Check(api+"register",202,login);
await Check(api+"login",403,login);
var first = await Letter(email,"confirm");
await Check(api+"resend",202,new {email});
var token = await Letter(email,"confirm",first);
await Check(api+"confirm",400,new {token=first});
await Check(api+"confirm",204,new {token});
await Check(api+"confirm",400,new {token});
var pair = await Check(api+"login",200,login);
string Access(JsonElement pair) => pair.GetProperty("accessToken").GetString();
var jwt = Access(pair);
var refresh = new {token=pair.GetProperty("refreshToken").GetString()};
var me = await Check(api+"me",200,null,jwt);
if (me.GetProperty("role").GetString() != "Listener") throw new Exception("Role");
await Check(api+"users",403,null,jwt);
pair = await Check(api+"refresh",200,refresh);
await Check(api+"refresh",401,refresh);
await Check(api+"me",401,null,jwt);
jwt = Access(pair);

var wav = new MemoryStream();
using var writer = new BinaryWriter(wav);
int size = 8000*18*2;
writer.Write("RIFF"u8); writer.Write(36+size); writer.Write("WAVEfmt "u8);
writer.Write(16); writer.Write((short)1); writer.Write((short)1);
writer.Write(8000); writer.Write(16000); writer.Write((short)2); writer.Write((short)16);
writer.Write("data"u8); writer.Write(size);
for (int i=0;i<size/2;i++) writer.Write((short)(Math.Sin(i*2*Math.PI*440/8000)*8000));
var form = new MultipartFormDataContent();
form.Add(new ByteArrayContent(wav.ToArray()),"file","sample.wav");
var track = await Check(media+"/audio",201,form,jwt);
var url = media+track.GetProperty("stream").GetString();
await Check(url,401);
await Check(url,206,null,jwt,"bytes=0-99");
await Check(url,416,null,jwt,"bytes=99999999-");
await Check(url+"?preview=true",200,null,jwt);
var other = Guid.NewGuid()+"@example.org";
await Check(api+"register",202,new {email=other,password});
await Check(api+"confirm",204,new {token=await Letter(other,"confirm")});
var second = Access(await Check(api+"login",200,new {email=other,password}));
await Check(url,404,null,second);
await Check(api+"logout",204,new {},jwt);
await Check(url,401,null,jwt);
await Check(api+"refresh",401,new {token=pair.GetProperty("refreshToken").GetString()});
jwt = Access(await Check(api+"login",200,login));
await Check(api+"forgot",202,new {email});
var reset = new {token=await Letter(email,"reset"),password="Changed_1234"};
await Check(api+"reset",204,reset);
await Check(api+"reset",400,reset);
await Check(api+"me",401,null,jwt);
await Check(api+"login",401,login);
await Check(api+"login",200,new {email,reset.password});

var key = Env("LIQPAY_KEY");
var data = Convert.ToBase64String(Encoding.UTF8.GetBytes("""{"order_id":"demo","status":"sandbox"}"""));
var signature = Convert.ToBase64String(SHA3_256.HashData(Encoding.UTF8.GetBytes(key+data+key)));
FormUrlEncodedContent Callback(string sig) => new(new Dictionary<string,string>{{"data",data},{"signature",sig}});
await Check(payments+"/payments/callback",200,Callback(signature));
await Check(payments+"/payments/callback",401,Callback("AAAA"));
Console.WriteLine($"All {passed} checks passed");
