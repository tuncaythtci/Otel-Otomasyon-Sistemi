using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace RagnerHotel.Controllers
{
    public class HomeController : Controller
    {
        private const string FirebaseUrl = "https://ragnarotel-default-rtdb.firebaseio.com/";
        private readonly HttpClient _http;

        public HomeController(IHttpClientFactory httpClientFactory)
        {
            _http = httpClientFactory.CreateClient();
        }

        private async Task<Dictionary<string, OdaBilgi>> OdalariGetir()
        {
            try
            {
                var response = await _http.GetAsync(FirebaseUrl + "Odalar.json");
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    if (json == "null") return new Dictionary<string, OdaBilgi>();

                    var odalar = JsonSerializer.Deserialize<Dictionary<string, OdaBilgi>>(
                        json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                        ?? new Dictionary<string, OdaBilgi>();

                    foreach (var oda in odalar)
                    {
                        if (!string.IsNullOrEmpty(oda.Value.CikisTarihi))
                        {
                            if (DateTime.TryParse(oda.Value.CikisTarihi, out DateTime cikis))
                            {
                                if (DateTime.Today > cikis)
                                {
                                    var bos = new OdaBilgi { Durum = "Musait", CikisTarihi = "", AdSoyad = "", TC = "", Tarih = DateTime.Now.ToString("dd.MM.yyyy HH:mm") };
                                    var bosJson = JsonSerializer.Serialize(bos);
                                    var bosContent = new StringContent(bosJson, System.Text.Encoding.UTF8, "application/json");
                                    await _http.PutAsync(FirebaseUrl + $"Odalar/{oda.Key}.json", bosContent);
                                    oda.Value.Durum = "Musait";
                                    oda.Value.AdSoyad = "";
                                    oda.Value.TC = "";
                                }
                            }
                        }
                    }
                    return odalar;
                }
            }
            catch { }
            return new Dictionary<string, OdaBilgi>();
        }

        // ==================== SAYFALAR ====================
        public IActionResult Index() => View();
        public IActionResult Odalarimiz() => View();
        public IActionResult HizliKayit() => View();
        public IActionResult Giris() => View();

        public async Task<IActionResult> Resepsiyon()
        {
            ViewBag.Odalar = await OdalariGetir();
            ViewBag.Hata = null;
            return View();
        }

        public async Task<IActionResult> OdaDetay()
        {
            ViewBag.Odalar = await OdalariGetir();
            return View();
        }

        public async Task<IActionResult> Rezervasyon()
        {
            ViewBag.Odalar = await OdalariGetir();
            return View();
        }

        // ==================== GİRİŞ / KAYIT ====================
        [HttpPost]
        public async Task<IActionResult> GirisYap(string email, string sifre)
        {
            try
            {
                var response = await _http.GetAsync(FirebaseUrl + "Kullanicilar.json");
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    if (json != "null")
                    {
                        var kullanicilar = JsonSerializer.Deserialize<Dictionary<string, KullaniciBilgi>>(
                            json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        if (kullanicilar != null)
                        {
                            var bulunan = kullanicilar.Values.FirstOrDefault(k => k.Email == email && k.Sifre == sifre);
                            if (bulunan != null)
                            {
                                HttpContext.Session.SetString("KullaniciAdi", bulunan.AdSoyad ?? "");
                                HttpContext.Session.SetString("KullaniciTC", bulunan.TC ?? "");
                                HttpContext.Session.SetString("KullaniciEmail", bulunan.Email ?? "");
                                HttpContext.Session.SetString("KullaniciID", bulunan.TC ?? "");
                                return RedirectToAction("Rezervasyon");
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { TempData["GirisHata"] = "Hata: " + ex.Message; return RedirectToAction("Giris"); }
            TempData["GirisHata"] = "E-posta veya şifre hatalı!";
            return RedirectToAction("Giris");
        }

        [HttpPost]
        public async Task<IActionResult> UyeOl(string tcNo, string adSoyad, string email, string telefon, string sifre)
        {
            try
            {
                var kontrol = await _http.GetAsync(FirebaseUrl + "Kullanicilar.json");
                if (kontrol.IsSuccessStatusCode)
                {
                    var kontrolJson = await kontrol.Content.ReadAsStringAsync();
                    if (kontrolJson != "null")
                    {
                        var mevcutlar = JsonSerializer.Deserialize<Dictionary<string, KullaniciBilgi>>(
                            kontrolJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        if (mevcutlar != null && mevcutlar.Values.Any(k => k.Email == email))
                        {
                            TempData["GirisHata"] = "Bu e-posta zaten kayıtlı!";
                            return RedirectToAction("Giris");
                        }
                    }
                }
                var kullanici = new KullaniciBilgi { TC = tcNo, AdSoyad = adSoyad, Email = email, Telefon = telefon, Sifre = sifre, KayitTarihi = DateTime.Now.ToString("dd.MM.yyyy HH:mm") };
                var json = JsonSerializer.Serialize(kullanici);
                var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
                await _http.PutAsync(FirebaseUrl + $"Kullanicilar/{tcNo}.json", content);
                TempData["KayitBasari"] = "Kayıt başarılı! Şimdi giriş yapabilirsiniz.";
                return RedirectToAction("Giris");
            }
            catch (Exception ex) { TempData["GirisHata"] = "Kayıt hatası: " + ex.Message; return RedirectToAction("Giris"); }
        }

        public IActionResult CikisYap() { HttpContext.Session.Clear(); return RedirectToAction("Index"); }

        // ==================== REZERVASYON ====================
        [HttpPost]
        public async Task<IActionResult> RezervasyonKaydet(
            string tcNo, string adSoyad, string email, string telefon,
            string girisTarihi, string cikisTarihi, string odaTipi, string odaNo, string ozelIstek, string kisiSayisi, string toplamUcret)
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("KullaniciID")))
                return RedirectToAction("Giris");
            try
            {
                var rezervasyon = new
                {
                    TC = tcNo, AdSoyad = adSoyad, Email = email, Telefon = telefon,
                    GirisTarihi = girisTarihi, CikisTarihi = cikisTarihi,
                    OdaTipi = odaTipi, OdaNo = odaNo, KisiSayisi = kisiSayisi,
                    OzelIstek = ozelIstek, ToplamUcret = toplamUcret,
                    Durum = "Bekliyor", KayitTarihi = DateTime.Now.ToString("dd.MM.yyyy HH:mm")
                };
                var json = JsonSerializer.Serialize(rezervasyon);
                var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
                var rezId = DateTime.Now.Ticks.ToString();
                await _http.PutAsync(FirebaseUrl + $"Rezervasyonlar/{rezId}.json", content);

                if (!string.IsNullOrEmpty(odaNo))
                {
                    // Odayı "Rezerve" yap + misafir bilgisini kaydet
                    var odaDurum = new OdaBilgi
                    {
                        Durum = "Rezerve", CikisTarihi = cikisTarihi,
                        AdSoyad = adSoyad, TC = tcNo,
                        Tarih = DateTime.Now.ToString("dd.MM.yyyy HH:mm")
                    };
                    var odaJson = JsonSerializer.Serialize(odaDurum);
                    var odaContent = new StringContent(odaJson, System.Text.Encoding.UTF8, "application/json");
                    await _http.PutAsync(FirebaseUrl + $"Odalar/{odaNo}.json", odaContent);
                }

                TempData["RezBasari"] = $"Rezervasyonunuz alındı! Toplam ücret: {toplamUcret} ₺";
                return RedirectToAction("Rezervasyon");
            }
            catch (Exception ex) { TempData["RezHata"] = "Hata: " + ex.Message; return RedirectToAction("Rezervasyon"); }
        }

        // ==================== RESEPSİYON ====================
        [HttpPost]
        public async Task<IActionResult> ResepsiyonKaydet(
            string tcNo, string adSoyad, string telefon,
            string email, string girisTarihi, string cikisTarihi, string odaNo)
        {
            if (string.IsNullOrEmpty(odaNo))
            {
                ViewBag.Hata = "Lütfen bir oda seçin!";
                ViewBag.Odalar = await OdalariGetir();
                return View("Resepsiyon");
            }
            try
            {
                var misafir = new
                {
                    TC = tcNo, AdSoyad = adSoyad, Telefon = telefon, Email = email,
                    GirisTarihi = girisTarihi, CikisTarihi = cikisTarihi,
                    OdaNo = odaNo, KayitTarihi = DateTime.Now.ToString("dd.MM.yyyy HH:mm")
                };
                var json = JsonSerializer.Serialize(misafir);
                var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
                await _http.PutAsync(FirebaseUrl + $"Misafirler/{tcNo}.json", content);

                // Odayı "Dolu" yap + misafir bilgisini kaydet
                var odaDurum = new OdaBilgi
                {
                    Durum = "Dolu", CikisTarihi = cikisTarihi,
                    AdSoyad = adSoyad, TC = tcNo,
                    Tarih = DateTime.Now.ToString("dd.MM.yyyy HH:mm")
                };
                var odaJson = JsonSerializer.Serialize(odaDurum);
                var odaContent = new StringContent(odaJson, System.Text.Encoding.UTF8, "application/json");
                await _http.PutAsync(FirebaseUrl + $"Odalar/{odaNo}.json", odaContent);

                TempData["Basari"] = $"{adSoyad} - Oda {odaNo} başarıyla kaydedildi!";
                return RedirectToAction("Resepsiyon");
            }
            catch (Exception ex)
            {
                ViewBag.Hata = "Kayıt hatası: " + ex.Message;
                ViewBag.Odalar = await OdalariGetir();
                return View("Resepsiyon");
            }
        }
    }

    public class OdaBilgi
    {
        public string? Durum { get; set; }
        public string? Tarih { get; set; }
        public string? CikisTarihi { get; set; }
        public string? AdSoyad { get; set; }   // Misafir adı soyadı
        public string? TC { get; set; }          // Misafir TC
    }

    public class KullaniciBilgi
    {
        public string? TC { get; set; }
        public string? AdSoyad { get; set; }
        public string? Email { get; set; }
        public string? Telefon { get; set; }
        public string? Sifre { get; set; }
        public string? KayitTarihi { get; set; }
    }
}
