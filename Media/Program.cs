var b = Api.Create(args, "Media");
b.Services.AddHttpClient("auth", c =>
{
    c.BaseAddress = new Uri(b.Configuration.Need("AUTH_URL"));
    c.Timeout = TimeSpan.FromSeconds(5);
});
var app = b.Build();
app.Setup();
app.Run();
