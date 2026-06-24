var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddHttpClient();

// Arka planda oda durumlarını kontrol eden servis
builder.Services.AddHostedService<OdaKontrolServisi>();

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});
builder.Services.AddHttpContextAccessor();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();


// ==================== ARKA PLAN SERVİSİ ====================
// Her 1 dakikada bir çalışır, çıkış tarihi geçmiş odaları otomatik boşaltır

public class OdaKontrolServisi : BackgroundService
{
    private const string FirebaseUrl = "https://ragnarotel-default-rtdb.firebaseio.com/";
    private readonly IHttpClientFactory _httpClientFactory;

    public OdaKontrolServisi(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await OdaKontrolEt();
            // Her 1 dakikada bir kontrol et
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }

    private async Task OdaKontrolEt()
    {
        try
        {
            var http = _httpClientFactory.CreateClient();
            var response = await http.GetAsync(FirebaseUrl + "Odalar.json");

            if (!response.IsSuccessStatusCode) return;

            var json = await response.Content.ReadAsStringAsync();
            if (json == "null") return;

            var odalar = System.Text.Json.JsonSerializer.Deserialize<
                Dictionary<string, OdaKontrolBilgi>>(json,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (odalar == null) return;

            foreach (var oda in odalar)
            {
                // Sadece Dolu veya Rezerve odaları kontrol et
                if (oda.Value.Durum != "Dolu" && oda.Value.Durum != "Rezerve") continue;

                if (string.IsNullOrEmpty(oda.Value.CikisTarihi)) continue;

                if (DateTime.TryParse(oda.Value.CikisTarihi, out DateTime cikis))
                {
                    // Çıkış tarihi bugün veya geçmişse odayı boşalt
                    if (DateTime.Today >= cikis)
                    {
                        var bosOda = new { Durum = "Musait", Tarih = DateTime.Now.ToString("dd.MM.yyyy HH:mm"), CikisTarihi = "" };
                        var bosJson = System.Text.Json.JsonSerializer.Serialize(bosOda);
                        var content = new StringContent(bosJson, System.Text.Encoding.UTF8, "application/json");
                        await http.PutAsync(FirebaseUrl + $"Odalar/{oda.Key}.json", content);
                        Console.WriteLine($"[OdaKontrol] Oda {oda.Key} otomatik boşaltıldı.");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[OdaKontrol] Hata: {ex.Message}");
        }
    }
}

public class OdaKontrolBilgi
{
    public string? Durum { get; set; }
    public string? CikisTarihi { get; set; }
}
