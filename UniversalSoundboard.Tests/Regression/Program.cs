using UniversalSoundboard.Common;

int checks = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new Exception("FAILED: " + description);
    checks++;
}

StarterPackChecks.Run(Check);

Check(Catalog.Title("Blood_Drip_02.WAV") == "Blood Drip 02", "catalog preserves take numbers");
Check(Catalog.Title("Jump 2.0") == "Jump 2.0" && Catalog.Title(".wav") == ".wav",
    "catalog preserves meaningful dots and nonempty names");
Check(Catalog.Alternative("APPLAUS") == "applause" && Catalog.Alternative("voice") == "Stimme"
    && Catalog.Alternative("unlisted") == null, "catalog alternatives work in both directions");
Check(Catalog.Suggestions("  appla ", new[] { "crowd applause", "Applause", "applause" })
    .SequenceEqual(new[] { "Applaus", "Applause", "crowd applause" }),
    "catalog suggestions prefer prefixes and ignore duplicate casing");
Check(Catalog.Creator("https://freesound.org/people/Dave%20Welsh/sounds/194364/") == "Dave Welsh"
    && Catalog.Creator("https://example.org/sound") == null && Catalog.Creator(null) == null, "catalog creator");
Check(Catalog.WaveformPicture("https://cdn.freesound.org/previews/613/613274_3363799-hq.mp3").AbsoluteUri
    == "https://cdn.freesound.org/displays/613/613274_3363799_wave_L.png"
    && Catalog.WaveformPicture("https://example.org/a-hq.mp3") == null && Catalog.WaveformPicture(null) == null, "waveform picture");
Check(Catalog.MainTag("Big_Thunder.wav", new[] { "ambience", "thunder" }) == "thunder"
    && Catalog.MainTag("Take 3", new[] { "ambience", "rain" }) == "ambience"
    && Catalog.MainTag("Rain", Array.Empty<string>()) == null && Catalog.MainTag("Rain", null) == null, "main tag of a sound");
{
    // Two columns, four rows: the left one reaches the top, the right one only the middle.
    var picture = new byte[2 * 4 * 4];
    for (int y = 0; y < 4; y++) picture[4 * (y * 2) + 3] = 255;
    picture[4 * (1 * 2 + 1) + 3] = 255;
    Check(Waveform.FromPixels(picture, 2, 4, 2).SequenceEqual(new byte[] { 255, 127 }), "waveform from picture");
    Check(Waveform.FromPixels(new byte[32], 2, 4, 2).SequenceEqual(new byte[] { 0, 0 }), "empty waveform picture");
}
Check(Catalog.Suggestions(" ", Array.Empty<string>()).Length == 0, "blank catalog query");

using (var wav = new MemoryStream())
{
    using var writer = new BinaryWriter(wav);
    writer.Write("RIFF"u8);
    writer.Write(4 + 10 + 8 + Waveform.BarCount * 8);
    writer.Write("WAVEJUNK"u8);
    writer.Write(1);
    writer.Write((short)0); // Odd chunk plus padding.
    writer.Write("data"u8);
    writer.Write(Waveform.BarCount * 8);
    for (int i = 0; i < Waveform.BarCount; i++)
    {
        writer.Write((short)(i == 0 ? 16384 : 0));
        writer.Write((short)0);
        writer.Write((short)0);
        writer.Write(i == Waveform.BarCount - 1 ? short.MinValue : (short)0);
    }
    var peaks = Waveform.ReadPeaks(wav);
    Check(peaks.Length == Waveform.BarCount && peaks[0] == 127 && peaks[^1] == 255,
        "waveform preserves peaks from both channels and normalizes negative full scale");
    Check(peaks[1..^1].All(value => value == 0), "waveform keeps silent intervals");
    wav.SetLength(wav.Length - 1);
    bool rejected = false;
    try { Waveform.ReadPeaks(wav); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "waveform rejects truncated audio");
}

var loginStarted = DateTimeOffset.UtcNow;
var loginRequest = BrowserLoginProtocol.CreateRequest("https://dav-apps.tech", 1, "key+&=", false, "nonce");
var loginQuery = System.Web.HttpUtility.ParseQueryString(loginRequest.Query);
Check(loginRequest.AbsolutePath == "/login" && loginQuery["apiKey"] == "key+&=", "login request encodes API key");
Check(BrowserLoginProtocol.CreateRequest("https://dav-apps.tech", 1, "key", true, "nonce").AbsolutePath == "/signup", "signup route");
var callback = new Uri(loginQuery["redirectUrl"] + "&accessToken=a%2Bb%26c%3D");
Check(BrowserLoginProtocol.TryGetToken(callback, "nonce", loginStarted, loginStarted, out var loginToken)
    && loginToken == "a+b&c=", "website callback preserves state and decodes token");
Check(!BrowserLoginProtocol.TryGetToken(callback, null, loginStarted, loginStarted, out _), "unsolicited login rejected");
Check(!BrowserLoginProtocol.TryGetToken(callback, "different", loginStarted, loginStarted, out _), "old or mismatched login rejected");
Check(!BrowserLoginProtocol.TryGetToken(callback, "nonce", loginStarted, loginStarted.AddMinutes(10), out _), "expired login rejected");
Check(!BrowserLoginProtocol.TryGetToken(callback, "nonce", loginStarted, loginStarted.AddSeconds(-1), out _), "future timestamp rejected");
foreach (var invalidCallback in new[] {
    "https://login?state=nonce&accessToken=token",
    "universalsoundboard://login.evil?state=nonce&accessToken=token",
    "universalsoundboard://login/extra?state=nonce&accessToken=token",
    "universalsoundboard://user@login?state=nonce&accessToken=token",
    "universalsoundboard://login:123?state=nonce&accessToken=token",
    "universalsoundboard://login?state=nonce&accessToken=token#extra",
    "universalsoundboard://login?state=nonce&state=nonce&accessToken=token",
    "universalsoundboard://login?state=nonce&accessToken=a&accessToken=b",
    "universalsoundboard://login?state=nonce&accessToken=",
    "universalsoundboard://login?accessToken=token" })
    Check(!BrowserLoginProtocol.TryGetToken(new Uri(invalidCallback), "nonce", loginStarted, loginStarted, out _), "invalid callback rejected: " + invalidCallback);

const string id = "aB_cD-12345";
foreach (string url in new[] {
    $"https://youtu.be/{id}?si=shareToken",
    $"https://youtu.be/{id}?t=30#fragment",
    $"https://www.youtube.com/watch?v={id}&si=shareToken",
    $"https://www.youtube.com/watch?si=shareToken&v={id}&t=30",
    $"https://music.youtube.com/watch?v={id}",
    $"https://m.youtube.com/watch?v={id}",
    $"https://www.youtube.com/shorts/{id}?si=shareToken",
    $"https://youtube.com/live/{id}",
    $"https://youtube.com/embed/{id}",
    $"youtu.be/{id}",
    $"  HTTPS://YOUTU.BE/{id}  " })
{
    Check(YoutubeUrl.TryParse(url, out var actual, out var playlist) && actual == id && playlist == null,
        "valid URL: " + url);
}

Check(YoutubeUrl.TryParse($"https://youtube.com/watch?v={id}&list=PL_123-abc&index=2", out _, out var list)
    && list == "PL_123-abc", "playlist survives normalization");
foreach (var url in new[] {
    "", " ", null, "https://youtube.com/watch?v=", "https://youtu.be/short",
    $"https://youtu.be/{id}EXTRA", $"https://youtube.com.evil.test/watch?v={id}",
    $"https://notyoutube.com/watch?v={id}", $"ftp://youtu.be/{id}",
    $"https://youtu.be/{id}/extra", $"https://youtube.com/watch?v={id}%3Fsi%3Dx",
    "https://youtube.com/playlist?list=PL123", "https://youtube.com/shorts/",
    "https://youtube.com/watch?v=abc!2345678" })
{
    Check(!YoutubeUrl.TryParse(url, out _, out _), "reject incomplete/invalid URL: " + url);
}
for (int length = 0; length < id.Length; length++)
    Check(!YoutubeUrl.TryParse("https://youtu.be/" + id.Substring(0, length), out _, out _),
        "typing a partial video ID does not start a request");

// A second initialization must wait for the first, not return as if it had completed.
var gate = new AsyncOperationGate();
var entered = new TaskCompletionSource();
var release = new TaskCompletionSource();
var order = new List<int>();
var first = gate.RunAsync(async () => { order.Add(1); entered.SetResult(); await release.Task; order.Add(2); });
await entered.Task;
var second = gate.RunAsync(() => { order.Add(3); return Task.CompletedTask; });
Check(!second.IsCompleted && order.SequenceEqual(new[] { 1 }), "second initialization waits");
release.SetResult();
await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));
Check(order.SequenceEqual(new[] { 1, 2, 3 }), "initializations do not overlap");

var failedEntered = new TaskCompletionSource();
var failNow = new TaskCompletionSource();
var original = new InvalidOperationException("initialization failed");
var failed = gate.RunAsync(async () => { failedEntered.SetResult(); await failNow.Task; throw original; });
await failedEntered.Task;
bool retried = false;
var retry = gate.RunAsync(() => { retried = true; return Task.CompletedTask; });
Check(!retried, "retry waits for the failed attempt");
failNow.SetResult();
try { await failed; throw new Exception("Expected original exception"); }
catch (InvalidOperationException exception) { Check(ReferenceEquals(exception, original), "original exception preserved"); }
await retry.WaitAsync(TimeSpan.FromSeconds(5));
Check(retried, "failure releases the gate for retry");
try { await gate.RunAsync(() => throw original); }
catch (InvalidOperationException) { }
await gate.RunAsync(() => Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5));
Check(true, "synchronous failure also releases the gate");
// Exercise the real Sentry event enrichment without initializing a client or sending anything.
Exception audioFailure;
try { throw new InvalidOperationException("audio initialization test"); }
catch (Exception exception) { audioFailure = exception; }
audioFailure.Data["audio.stage"] = "AudioGraph";
audioFailure.Data["audio.status"] = "DeviceNotAvailable";
AudioDiagnostics.Annotate(audioFailure, "Initialize", 2, ".wav");
var audioEvent = AudioDiagnostics.EnrichEvent(new Sentry.SentryEvent(audioFailure));
Check(audioEvent.Tags["audio.stage"] == "AudioGraph", "specific failing stage preserved");
Check(audioEvent.Tags["audio.status"] == "DeviceNotAvailable", "native status is queryable");
Check(audioEvent.Tags["audio.output_count"] == "2", "output count attached");
Check(audioEvent.Tags["audio.file_type"] == ".wav", "file type attached without path");
Check(audioEvent.Extra["audio.exception_details"].ToString().Contains("Program"), "original exception trace preserved");
Check(audioEvent.Extra.ContainsKey("audio.capture_stack"), "capture-site fallback labelled separately");
var regularEvent = new Sentry.SentryEvent(new Exception("unrelated"));
Check(ReferenceEquals(AudioDiagnostics.EnrichEvent(regularEvent), regularEvent)
    && !regularEvent.Extra.ContainsKey("audio.exception_details"), "unrelated errors unchanged");
Check(ShareFileName.Create("Artist: Song / Live?", "mp3") == "Artist_ Song _ Live_.mp3",
    "share replaces characters rejected by Windows");
Check(ShareFileName.Create("a<>:\"/\\|?*\u0000\n", ".wav") == "a___________.wav",
    "share handles all forbidden characters and control characters");
Check(ShareFileName.Create("Grüße 🎵", "ogg") == "Grüße 🎵.ogg", "share preserves Unicode titles");
foreach (string reserved in new[] { "CON", "nul", "AUX", "PRN", "COM1", "LPT9", "COM¹", "CON.mix" })
    Check(ShareFileName.Create(reserved, "wav").StartsWith("_"), "share escapes device name " + reserved);
Check(ShareFileName.Create("... ", null) == "Sound.mp3", "share supplies empty name and extension defaults");
Check(ShareFileName.Create("Title. ", "wav") == "Title.wav", "share removes trailing dots and spaces");
Check(ShareFileName.Create(new string('a', 300), "mp3").Length == 120, "share bounds long names");
Check(ShareFileName.Create(new string('a', 115) + "🎵", "mp3") == new string('a', 115) + ".mp3",
    "share truncation preserves surrogate pairs");
Check(ShareFileName.Create("Sound", "../wav") == "Sound._wav", "extension cannot introduce a path");
var browserCompletion = new TaskCompletionSource<string>();
using (var browserCancellation = new CancellationTokenSource())
{
    var pendingBrowser = BrowserLoginProtocol.WaitForResultAsync(browserCompletion.Task, browserCancellation.Token);
    browserCancellation.Cancel();
    Check(await pendingBrowser == "Cancelled", "closing purchase dialog releases pending login");
    Check(!browserCompletion.Task.IsCompleted, "cancellation does not fabricate a login callback");
}
Check(await BrowserLoginProtocol.WaitForResultAsync(Task.FromResult("Success"), CancellationToken.None) == "Success",
    "browser success remains distinguishable from cancellation");
Check(await BrowserLoginProtocol.WaitForResultAsync(browserCompletion.Task, CancellationToken.None, TimeSpan.Zero) == "Timeout",
    "missing callback reports a timeout");
AudioLoopChecks.Run(Check);
PitchQualityChecks.Run(Check);
YoutubeAudioChecks.Run(Check);
await SessionTrackingChecks.Run(Check);
Console.WriteLine($"Passed {checks} regression checks.");
