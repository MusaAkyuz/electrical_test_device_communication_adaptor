# Proje Instruction Dosyası: Elektriksel Güvenlik Test Cihazları için Ortak Adaptör Kütüphanesi

## 1. Proje Amacı

Farklı marka/model elektriksel güvenlik test cihazlarıyla (AİNUO AN16 serisi, Associated
Research OMNIA/OMNIA II, ileride eklenebilecek 3. bir marka) RS232 üzerinden haberleşen,
tüm .NET projelerimizde (ASP.NET Framework 4.7.2 ve .NET Core/5/6/7/8/9/10 karışık ortam)
ortak kullanılabilecek tek bir sınıf kütüphanesi (DLL) geliştirmek.

Amaç: üst katman uygulama kodunun hangi cihazla konuştuğunu bilmesine gerek kalmadan,
ortak bir arayüz (`IDeviceAdapter`) üzerinden test başlatma, durdurma ve sonuç okuma
işlemlerini gerçekleştirebilmesi (Adaptör / Adapter Pattern).

**Ölçek notu:** Şu an için 2-3 cihaz markası destekleniyor. Bu nedenle tam config-driven /
no-code (YAML ile yeni cihaz tanımlama) mimarisine GİDİLMEYECEK. Yaklaşım: adaptör
pattern + interface + factory. Yeni cihaz eklenirken sadece yeni bir adaptör sınıfı
yazılacak, mevcut kod değişmeyecek (Open/Closed prensibi).

---

## 2. Hedef Platform ve Uyumluluk

- **Kütüphane hedef framework:** `netstandard2.0`
  - Hem .NET Framework 4.7.2+ hem de .NET Core 2.0+ / .NET 5-10 tarafından desteklenir.
  - Framework projelerine de Core projelerine de doğrudan `PackageReference` /
    `Reference` ile eklenebilir.
- Eğer ileride netstandard2.0'da bulunmayan bir API gerekirse (örn. platforma özel
  performans API'leri), **multi-targeting** kullan:
  ```xml
  <TargetFrameworks>net472;netstandard2.0;net8.0</TargetFrameworks>
  ```
  Framework'e özel kod bloklarını `#if NET472 ... #endif` ile minimumda tut.
- **Dağıtım şekli:** Kurum içi NuGet feed (Azure Artifacts / GitHub Packages / local
  feed) üzerinden versiyonlanmış paket olarak yayınla. Kaynak kopyalama veya proje
  referansı ile paylaşma YÖNTEMİ KULLANILMASIN — versiyon kontrolü kaybolur.

### Platform bağımlılığı uyarısı
`System.IO.Ports` .NET Framework'te yerleşiktir; .NET Core/5+'ta ayrı NuGet paketi
olarak gelir ve Windows dışında (Linux/container) davranış farklılıkları / kısıtlamalar
olabilir. Projelerin çalışma ortamı sadece Windows ise sorun yok; Linux/container
hedefi varsa bu ayrıca test edilmeli ve dokümante edilmeli.

---

## 3. Mimari Bileşenler

### 3.1. Ortak model: `TestResult`

Her iki (veya daha fazla) cihazın farklı status kod sistemlerini **tek bir ortak modele**
normalize et. Cihaza özgü ham kodlar asla üst katmana sızmamalı.

```csharp
public class TestResult
{
    public int Step { get; set; }
    public TestType TestType { get; set; }      // enum: ACW, DCW, IR, GROUND, TOUCH_CURRENT, POWER, ...
    public TestStatus Status { get; set; }       // enum: PASS, FAIL_UPPER, FAIL_LOWER, ABORTED, RUNNING, UNKNOWN, ...
    public double MeasuredValue { get; set; }
    public string Unit { get; set; }
    public double? OutputValue { get; set; }      // varsa (örn. çıkış voltajı)
    public TimeSpan? ElapsedTime { get; set; }
    public string RawResponse { get; set; }       // debug/loglama için ham cihaz yanıtı SAKLANMALI
}

public enum TestStatus
{
    Unknown,
    Running,
    Pass,
    FailUpper,
    FailLower,
    ArcFailure,
    LeakageProtection,
    HardwareProtection,
    OpenCircuitProtection,
    Aborted
}
```

> Not: AİNUO'nun 0-48 arası ayrık hata kodları ile OMNIA'nın meter-tabanlı status
> yapısı birbirinden farklı; her adaptör kendi ham kodunu bu enum'a **kendi içinde**
> map'lemekten sorumludur. Mapping tabloları adaptör sınıfının içinde, bir
> `private static readonly Dictionary<...>` olarak tutulmalı (kod okunabilirliği için).

### 3.2. Ortak arayüz: `IDeviceAdapter`

```csharp
public interface IDeviceAdapter : IDisposable
{
    Task ConnectAsync(DeviceConnectionOptions options, CancellationToken ct = default);
    Task DisconnectAsync(CancellationToken ct = default);

    Task StartTestAsync(CancellationToken ct = default);
    Task StopTestAsync(CancellationToken ct = default);   // RESET

    Task<IReadOnlyList<TestResult>> ReadAllResultsAsync(CancellationToken ct = default);
    Task<TestResult> ReadStepAsync(int stepNumber, CancellationToken ct = default);

    Task<DeviceStatus> GetStatusAsync(CancellationToken ct = default);
}
```

**Kritik nokta — `ReadAllResultsAsync`:**
- AİNUO'da native destekli (`TD?` tek komutla tüm adımları + grup sonucunu döner).
- OMNIA'da native YOK. OMNIA adaptörü bu metodu **emüle etmeli**: önce `FT?`/`ST?` ile
  toplam step sayısını öğren, sonra her step için `RD n?` döngüsüyle sonuçları topla ve
  tek bir listede birleştirip dön. Bu emülasyon adaptörün içinde gizli kalmalı, çağıran
  kod OMNIA mı AİNUO mu olduğunu bilmemeli.

**Step numaralandırma farkı:** OMNIA'da step no dosyadaki kayıtlı sıradır (yürütme
sırası değil); AİNUO'da yürütme sırasıdır. Bu fark da adaptör içinde saklı kalmalı.

### 3.3. Bağlantı ayarları: `DeviceConnectionOptions`

Konfigürasyonu (appsettings.json / app.config / hardcoded) kütüphaneden AYIR. Kütüphane
sadece POCO bir seçenek nesnesi kabul etsin, kaynağını çağıran taraf belirlesin:

```csharp
public class DeviceConnectionOptions
{
    public string PortName { get; set; }         // "COM3"
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public StopBits StopBits { get; set; } = StopBits.One;
    public Parity Parity { get; set; } = Parity.None;
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);
    public HandshakeMode Handshake { get; set; }  // None | AckNak (cihaza göre)
}
```

> **Güncelleme (feature/multi-transport):** Yukarıdaki tek sınıf tasarımı, RS232 +
> Ethernet desteği eklenirken taşıma katmanına özel iki alt sınıfa bölündü:
> `DeviceConnectionOptions` artık soyut taban (`Timeout`, `Handshake`); somut tipler
> `SerialConnectionOptions` (`PortName`, `BaudRate`, `DataBits`, `Parity`, `StopBits`)
> ve `TcpConnectionOptions` (`Host`, `Port` — varsayılan 10001, `ConnectTimeout`).
> `Transport/TransportFactory.cs`, verilen options tipine göre `SerialPortTransport`
> veya `TcpTransport` üretir; adaptörler (`AinuoAdapter`/`OmniaAdapter`) hangi taşıma
> katmanının kullanıldığını bilmez. Detaylar için bkz. Bölüm 9'daki Ethernet notu.

### 3.4. Fabrika: `DeviceAdapterFactory`

```csharp
public static class DeviceAdapterFactory
{
    public static IDeviceAdapter Create(DeviceBrand brand)
    {
        return brand switch
        {
            DeviceBrand.Ainuo => new AinuoAdapter(),
            DeviceBrand.Omnia => new OmniaAdapter(),
            _ => throw new NotSupportedException($"Desteklenmeyen cihaz: {brand}")
        };
    }
}
```

### 3.5. Transport soyutlaması (test edilebilirlik için)

Adaptör sınıfları doğrudan `System.IO.Ports.SerialPort`'a değil, bir `ITransport`
arayüzüne bağımlı olmalı:

```csharp
public interface ITransport
{
    Task WriteAsync(string data, CancellationToken ct = default);
    Task<string> ReadAsync(CancellationToken ct = default);
    bool IsOpen { get; }
}
```

Gerçek ortamda `SerialPortTransport : ITransport` kullanılır; birim testlerinde
`FakeTransport : ITransport` ile sahte cihaz yanıtları (`"RD 1,0,2,0.0s,4.12kV,>40mA"`
gibi) verilerek parse mantığı cihaz bağlamadan doğrulanır.

---

## 4. Cihaza Özgü Protokol Notları (Adaptör İçi Uygulama Detayları)

### 4.1. AİNUO (AN16 serisi)
- Terminatör: gönderirken `\r\n` veya `\r`, cihaz yanıtı `\n` ile biter.
- Handshake yok — komut gönderilir, direkt yanıt gelir.
- `TD?` → tüm adımları + genel grup sonucunu tek yanıtta döner
  (`step;step;step;...;grup_sonucu` formatında, `;` ile ayrılmış).
- `RD <n>?` → tek adımın sonucu (`n` = 0-49, `-1` = aktif adım).
- Paralel test durumunda birden fazla istasyon sonucu aynı yanıt içinde `;` ile
  ayrılarak gelebilir — adaptör bunu ayrıştırıp doğru istasyona eşlemeli.
- Sonuç kodları: 0-48 arası ayrık, çok sayıda hata tipi (bkz. cihaz manuel Ek B).

### 4.2. OMNIA (Associated Research)
- Terminatör: `NL` (0x0A).
- Handshake VAR: her komut sonrası cihaz ACK (0x06) veya NAK (0x15) döner — adaptör bu
  onayı bekleyip veri okumaya öyle geçmeli.
- `TD?` → sadece aktif/son çalıştırılan adımın verisini döner (tüm adımlar DEĞİL).
- `RD <nn>?` → belirli bir adımın sonucu (nn = dosyadaki kayıtlı step no, 1-10000).
- `*IDN?` → cihaz kimlik bilgisi (marka, model, seri no, firmware) — bağlantı
  doğrulama/health-check için kullanılabilir.
- Format: `{step, test_type, status, meter1, meter2, meter3}` — birim yazılmaz, sadece
  sayısal değer (örn. akım her zaman µA cinsinden döner).

### 4.3. Saha Doğrulama Durumu

| Cihaz | RS232 | Ethernet |
|---|---|---|
| AİNUO AN16 | Kayıt yok — sonuç bu tabloya işlenmeli | **Denendi, çalışmıyor** — `AinuoAdapter.ConnectAsync` `TcpConnectionOptions` verilirse `NotSupportedException` fırlatır |
| OMNIA / OMNIA II | **YAPILACAK:** saha testi yapılmadı | **YAPILACAK:** saha testi yapılmadı |

> **TODO (OMNIA):** OMNIA adaptörü şu ana kadar yalnızca `FakeTransport` ile, kılavuzdaki
> örnek yanıtlara karşı test edildi; gerçek cihazla ne RS232 ne Ethernet üzerinden
> doğrulandı. Her iki bağlantı tipi de TestHarness ile sahada denenmeli:
> bağlan → `*IDN?` → `ST?` → `RD n?` (tüm adımlar) → `TEST`/`RESET`.
> RS232 için kontrol listesi: null-modem/düz kablo, 9600/8/1/parity yok,
> `HandshakeMode.AckNak`, Ethernet kartı (Opsiyon 09) takılıyken RS232 arayüzünün
> hâlâ aktif olup olmadığı. Sonuçlar bu tabloya işlenmeli.

---

## 5. Kütüphane İçi Genel Prensipler

1. **DI container'a bağımlı olma.** Framework tarafı Unity/Autofac, Core tarafı
   `Microsoft.Extensions.DependencyInjection` kullanıyor olabilir. Kütüphane sadece
   interface + constructor injection sağlasın; opsiyonel olarak
   `IServiceCollection` için bir extension method eklenebilir
   (`services.AddDeviceAdapters()`), ama bu ayrı, opsiyonel bir paket/dosya olmalı,
   çekirdek mantığa karıştırılmamalı.
2. **Loglama:** Somut bir logger'a değil, `Microsoft.Extensions.Logging.Abstractions`
   paketindeki `ILogger<T>` arayüzüne bağımlı ol (bu paket hem Framework hem Core'da
   çalışır).
3. **Async/await:** Kütüphane içindeki tüm `await` çağrılarında
   `.ConfigureAwait(false)` kullan. Aksi halde eski ASP.NET (SynchronizationContext
   olan) ortamlarında deadlock riski oluşur.
4. **Nullable reference types:** Framework tarafı bu özelliği desteklemeyebilir/farklı
   davranabilir. `#nullable enable` kullanılacaksa bunun sadece derleme zamanı analiz
   sağladığı, Framework tarafında runtime garantisi olmadığı bilinerek ilerlenmeli.
5. **Hata yönetimi:**
   - Zaman aşımı (timeout) senaryosu net şekilde ele alınmalı — özellikle OMNIA'da
     ACK bekleme + veri bekleme iki ayrı adım olduğundan iki ayrı timeout söz konusu
     olabilir.
   - Parse hatası / bozuk-kısmi yanıt durumunda sessizce yutma YAPMA; anlamlı bir
     exception (`DeviceCommunicationException`) fırlat, içine `RawResponse`'u ekle.
   - Test sürerken yapılan sorgular `TestStatus.Running` ile temsil edilmeli.
6. **Ham veri saklama:** `TestResult.RawResponse` alanı her zaman doldurulmalı —
   ileride "parse hatalıydı, gerçek veri neydi" sorusuna cevap verebilmek için.

---

## 6. Proje Klasör/Katman Yapısı (Önerilen)

```
DeviceAdapter.Core/                    (netstandard2.0 class library)
  Models/
    TestResult.cs
    TestStatus.cs (enum)
    TestType.cs (enum)
    DeviceStatus.cs
    DeviceConnectionOptions.cs
  Abstractions/
    IDeviceAdapter.cs
    ITransport.cs
  Transport/
    SerialPortTransport.cs
  Adapters/
    AinuoAdapter.cs
    OmniaAdapter.cs
  Factory/
    DeviceAdapterFactory.cs
    DeviceBrand.cs (enum)
  Exceptions/
    DeviceCommunicationException.cs

DeviceAdapter.Extensions.DependencyInjection/   (opsiyonel, ayrı paket)
  ServiceCollectionExtensions.cs

DeviceAdapter.Tests/                   (xUnit veya NUnit, multi-target: net472;net8.0)
  Fakes/
    FakeTransport.cs
  AinuoAdapterTests.cs
  OmniaAdapterTests.cs
```

---

## 7. Uygulama (Development) Yol Haritası — Sıralı Adımlar

1. `DeviceAdapter.Core` adında yeni bir **Class Library (.NET Standard 2.0)** projesi
   oluştur.
2. `Models/` klasöründe `TestResult`, `TestStatus`, `TestType`, `DeviceStatus`,
   `DeviceConnectionOptions` sınıflarını tanımla.
3. `Abstractions/` klasöründe `IDeviceAdapter` ve `ITransport` arayüzlerini yaz.
4. `Transport/SerialPortTransport.cs` içinde `System.IO.Ports.SerialPort` tabanlı
   gerçek implementasyonu yaz (NuGet: `System.IO.Ports` — Framework'te zaten yerleşik,
   Core'da paket olarak gelir).
5. `Adapters/AinuoAdapter.cs`:
   - `TD?` ve `RD n?` komutlarını gönder/parse et (bkz. Bölüm 4.1).
   - Ham status kodlarını `TestStatus` enum'una map'le.
6. `Adapters/OmniaAdapter.cs`:
   - ACK/NAK handshake mantığını uygula.
   - `ReadAllResultsAsync` metodunu `FT?`/`ST?` + döngüsel `RD n?` ile emüle et
     (bkz. Bölüm 4.2).
   - Ham status/meter verisini `TestStatus`/`TestResult`'a map'le.
7. `Factory/DeviceAdapterFactory.cs` ile cihaz seçimini soyutla.
8. `DeviceAdapter.Tests` projesini kur (multi-target `net472;net8.0`), `FakeTransport`
   ile her iki adaptörün parse mantığını, gerçek cihaz bağlamadan, örnek ham yanıt
   string'leriyle test et (bkz. Bölüm 3.5 ve Bölüm 4'teki örnek yanıt formatları).
9. `dotnet pack` ile NuGet paketi oluştur, local feed'e at, mevcut projelerden birine
   (tercihen az riskli, küçük bir proje) referans verip deneme entegrasyonu yap.
10. Sorunsuz çalıştığı doğrulanınca kurumsal NuGet feed'e yayınla, sürüm numarası
    (`1.0.0`) ile etiketle, kademeli olarak diğer projelere yay.
11. (Opsiyonel, ihtiyaç olursa) `DeviceAdapter.Extensions.DependencyInjection` paketini
    ayrı bir NuGet paketi olarak ekle.

---

## 8. Kabul Kriterleri (Definition of Done)

- [ ] Kütüphane hem bir .NET Framework 4.7.2 test projesinde hem bir .NET 8+ test
      projesinde referans olarak eklenip derleniyor.
- [ ] `IDeviceAdapter` üzerinden hem AİNUO hem OMNIA için `StartTestAsync`,
      `StopTestAsync`, `ReadAllResultsAsync`, `ReadStepAsync` çağrıları çalışıyor.
- [ ] OMNIA için `ReadAllResultsAsync` emülasyonu doğru step sayısını buluyor ve tüm
      adımları eksiksiz döndürüyor.
- [ ] Her iki adaptörün ham status kodları doğru şekilde ortak `TestStatus` enum'una
      map'leniyor (birim testleriyle doğrulanmış).
- [ ] Bozuk/eksik yanıt senaryosunda anlamlı bir exception fırlatılıyor, uygulama
      çökmüyor.
- [ ] Timeout senaryosu (cihaz yanıt vermiyor) yönetiliyor.
- [ ] Kütüphane herhangi bir somut DI container'a veya somut logger implementasyonuna
      derleme zamanı bağımlı değil.
- [ ] NuGet paketi olarak oluşturulup en az bir gerçek projeye entegre edilip test
      edilmiş.
- [ ] `RawResponse` alanı her `TestResult`'ta dolu geliyor (debug amaçlı).

---

## 9. Şimdilik Kapsam Dışı Bırakılanlar (Bilinçli Kararlar)

- Config-driven / no-code cihaz tanımlama (YAML ile yeni marka ekleme) — 2-3 cihaz
  ölçeğinde gereksiz karmaşıklık olarak değerlendirildi, yapılmayacak.
- RS485 çoklu cihaz adresleme senaryosu — şu an gerekmiyor, ileride ihtiyaç olursa
  `DeviceConnectionOptions`'a `Rs485Address` alanı eklenerek genişletilebilir.
- GPIB arayüzü — henüz hedeflenmiyor, ama ileride `ITransport` implementasyonu olarak
  eklenebilir.
- ~~Ethernet arayüzü~~ — **eklendi** (`feature/multi-transport`). OMNIA/OMNIA II'de
  Ethernet Card opsiyonu (Opsiyon 09) takılıysa desteklenir; kılavuz "The Ethernet
  interface provides all of the function control of the standard RS-232 interface"
  diyor, yani komut seti ve ACK/NAK handshake birebir aynı, sadece taşıma katmanı
  (`TcpTransport`) değişiyor — adaptörde hiçbir değişiklik gerekmedi. Kaynak port
  10001. **AN16'da ise LAN üzerinden komut protokolü kılavuzda tanımlı DEĞİL**
  (haberleşme portu teknik özellik tablosunda "RS232, opsiyonel RS485/GPIB" olarak
  geçer; arka paneldeki LAN konnektörünün kılavuzdaki tek belgelenmiş işlevi MES
  entegrasyonudur). **Sahada denendi, ÇALIŞMIYOR:** cihazın "TCP" menüsünde tek alan
  seti "TCP Server IP Address" / "TCP Server Port" — bu isimlendirme (kendi IP'si değil,
  bağlanılacak bir sunucunun adresi istenmesi) cihazın bu ekranda TCP **client** olarak
  davrandığını, gelen bağlantı kabul eden bir server AÇMADIĞINI gösteriyor (OMNIA'nın
  "Device IP Address" alanıyla tam tersi bir isimlendirme). Doğrulama: cihaza ping dahi
  atılamadı, ağ üzerinde bulunamadı. Sonuç: **AN16 için `TcpTransport` kullanılamaz,
  RS232 tek yoldur.** `TcpConnectionOptions`/`TransportFactory` OMNIA'ya özel kalmalı;
  `AinuoAdapter` TCP ayarını reddeder. OMNIA Ethernet'i de henüz sahada doğrulanmadı
  (bkz. Bölüm 4.3).
- Üçüncü bir marka (örn. Chroma, Kikusui) — mimari buna açık bırakıldı
  (yeni `IDeviceAdapter` implementasyonu eklemek yeterli), ancak şu an geliştirme
  kapsamında değil.