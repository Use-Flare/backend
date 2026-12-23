using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Diagnostics;

[ApiController, Route("audio")]
public class AudioController(IHttpClientFactory clients) : ControllerBase
{
    static readonly SemaphoreSlim slots = new(2);
    static string Folder(Guid owner, Guid track) => Path.GetFullPath($"tracks/{owner}/{track}");

    async Task<Viewer?> GetUser()
    {
        if (!Request.Headers.ContainsKey("Authorization")) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        request.Headers.Authorization = System.Net.Http.Headers.AuthenticationHeaderValue.TryParse(
            Request.Headers.Authorization, out var header) ? header : null;
        using var response = await clients.CreateClient("auth").SendAsync(request);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<Viewer>();
    }

    [HttpPost, EnableRateLimiting("limited"), RequestSizeLimit(22_000_000)]
    [ProducesResponseType(typeof(Track),201)]
    public async Task<IActionResult> Upload(IFormFile file)
    {
        var user = await GetUser();
        if (user == null) return Unauthorized();
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext != ".wav" && ext != ".mp3") return BadRequest();
        if (file.Length is 0 or > 20971520) return StatusCode(413);
        if (!await slots.WaitAsync(0)) return StatusCode(429);
        var id = Guid.NewGuid();
        var folder = Folder(user.Id, id);
        var done = false;
        try
        {
            Directory.CreateDirectory(folder);
            var input = Path.Combine(folder, "input" + ext);
            await using (var stream = System.IO.File.Create(input))
                await file.CopyToAsync(stream);
            if (!await ConvertAudio(folder, "input"+ext, ext[1..], "full.mp3", 600) ||
                !await ConvertAudio(folder, "full.mp3", "mp3", "preview.mp3", 15))
                return Problem(statusCode:422, title:"Cannot decode audio");
            System.IO.File.Delete(input);
            done = true;
            return Created("/audio/" + id, new Track(id, "/audio/" + id, "/audio/" + id + "?preview=true"));
        }
        finally
        {
            slots.Release();
            if (!done && Directory.Exists(folder)) Directory.Delete(folder,true);
        }
    }

    static async Task<bool> ConvertAudio(string folder, string source, string format, string output, int seconds)
    {
        var start = new ProcessStartInfo("ffmpeg") { WorkingDirectory = folder,
            UseShellExecute = false, RedirectStandardError = true };
        foreach (var arg in new[] { "-nostdin","-v","error","-protocol_whitelist","file","-f",format,
            "-i",source,"-vn","-map_metadata","-1","-t",seconds.ToString(),"-ac","2","-ar","44100" })
            start.ArgumentList.Add(arg);
        if (seconds == 600)
        {
            start.ArgumentList.Add("-af");
            start.ArgumentList.Add("loudnorm=I=-16:TP=-1.5:LRA=11");
        }
        foreach (var arg in new[] { "-c:a","libmp3lame","-b:a","128k",output }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        process.BeginErrorReadLine();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); await process.WaitForExitAsync(); return false; }
        return process.ExitCode == 0 && new FileInfo(Path.Combine(folder,output)).Length > 500;
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(200), ProducesResponseType(206), ProducesResponseType(416)]
    public async Task<IActionResult> Play(Guid id, bool preview = false)
    {
        var user = await GetUser();
        if (user == null) return Unauthorized();
        var path = Path.Combine(Folder(user.Id,id), preview ? "preview.mp3" : "full.mp3");
        if (!System.IO.File.Exists(path)) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return PhysicalFile(path, "audio/mpeg", enableRangeProcessing:true);
    }
}
public record Track(Guid Id, string Stream, string Preview);
