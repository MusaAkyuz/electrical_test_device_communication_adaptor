# Electrical_Test_Device_Communication_Dll

AİNUO AN16 serisi ve Associated Research OMNIA/OMNIA II elektriksel güvenlik test
cihazlarıyla RS232 üzerinden haberleşen, ortak bir arayüz (`IDeviceAdapter`) üzerinden
kullanılabilen `netstandard2.0` sınıf kütüphanesi. Hem .NET Framework 4.7.2+ hem de
.NET Core/5-10 projelerinden referans verilebilir.

Protokol detayları için bkz. [CLAUDE.md](CLAUDE.md) ve
[`Electrical_Test_Device_Communication_Dll/Adapters/DataSheets/`](Electrical_Test_Device_Communication_Dll/Adapters/DataSheets/)
altındaki cihaz manuelleri.

## Gereksinimler

- Kütüphane: `netstandard2.0`
- Bağımlılıklar: `System.IO.Ports`, `Microsoft.Extensions.Logging.Abstractions`
- Test projesi: `net472` + `net8.0` (xUnit)

## Projeye Ekleme

### 1) Proje referansı (aynı repo / mono-repo içinde)

Tüketici proje ile bu proje aynı çözüm ağacındaysa:

```bash
dotnet add <TüketiciProje>.csproj reference "..\Electrical_Test_Device_Communication_Dll\Electrical_Test_Device_Communication_Dll.csproj"
```

veya `.sln` dosyasına ekleyip Visual Studio'dan "Add Reference" ile bağlayın.

### 2) Derlenmiş DLL referansı (hızlı deneme / farklı repo)

```bash
dotnet build Electrical_Test_Device_Communication_Dll\Electrical_Test_Device_Communication_Dll.csproj -c Release
```

Çıktı: `Electrical_Test_Device_Communication_Dll\bin\Release\netstandard2.0\Electrical_Test_Device_Communication_Dll.dll`

Bu DLL'i tüketici projede doğrudan referans olarak ekleyin (Visual Studio: Add Reference
> Browse, veya `.csproj`'a manuel `<Reference>` girişi). Bu yöntemde versiyon takibi
olmadığı için sadece hızlı denemeler için önerilir.

### 3) NuGet paketi (kurumsal / kalıcı kullanım — önerilen)

CLAUDE.md'de tanımlanan hedef dağıtım şekli budur. Kurumsal NuGet feed henüz kurulmadıysa
şu an için yerel bir NuGet feed ile deneyebilirsiniz:

```bash
dotnet pack Electrical_Test_Device_Communication_Dll\Electrical_Test_Device_Communication_Dll.csproj -c Release -o ./nupkg
dotnet nuget push ./nupkg/*.nupkg --source <yerel-veya-kurumsal-feed-url>
```

Tüketici projede:

```bash
dotnet add package Electrical_Test_Device_Communication_Dll --source <feed-url>
```

## Hızlı Başlangıç

```csharp
using Electrical_Test_Device_Communication_Dll.Factory;
using Electrical_Test_Device_Communication_Dll.Models;

var options = new DeviceConnectionOptions
{
    PortName = "COM3",
    BaudRate = 38400,       // AN16 varsayılanı 38400, OMNIA varsayılanı 9600 — cihazınıza göre ayarlayın
    Handshake = HandshakeMode.None
};

using var adapter = DeviceAdapterFactory.Create(DeviceBrand.Ainuo); // veya DeviceBrand.Omnia

await adapter.ConnectAsync(options);
await adapter.StartTestAsync();

var results = await adapter.ReadAllResultsAsync();
foreach (var step in results.Steps)
{
    Console.WriteLine($"Adım {step.Step}: {step.TestType} -> {step.Status} " +
                       $"({step.MeasuredValue}{step.Unit})");
}

await adapter.StopTestAsync();
await adapter.DisconnectAsync();
```

## Adaptör Kullanımı — Adım Adım

### 1. Doğru adaptörü seçin

```csharp
using Electrical_Test_Device_Communication_Dll.Factory;

IDeviceAdapter adapter = DeviceAdapterFactory.Create(DeviceBrand.Ainuo);
// veya
IDeviceAdapter adapter = DeviceAdapterFactory.Create(DeviceBrand.Omnia);
```

Üst katman kodu, hangi markayla konuştuğunu bilmek zorunda değildir — sadece
`IDeviceAdapter` üzerinden çalışır.

### 2. Bağlantı ayarlarını oluşturup bağlanın

```csharp
var options = new DeviceConnectionOptions
{
    PortName = "COM3",
    BaudRate = 9600,        // AN16: 9600/19200/38400 (varsayılan 38400); OMNIA: sabit 9600
    DataBits = 8,
    StopBits = StopBits.One,
    Parity = Parity.None,
    Timeout = TimeSpan.FromSeconds(5)
};

await adapter.ConnectAsync(options);
```

Kaynağı (appsettings.json, app.config, hardcoded) tamamen çağıran tarafın
sorumluluğundadır; kütüphane sadece bu POCO'yu kabul eder.

### 3. Testi başlatın / durdurun

```csharp
await adapter.StartTestAsync();  // Cihaza "TEST" komutunu gönderir
...
await adapter.StopTestAsync();   // Cihaza "RESET" komutunu gönderir (iptal / arıza sıfırlama)
```

### 4. Sonuçları okuyun

Tüm adımları tek seferde okumak için:

```csharp
TestResultSet results = await adapter.ReadAllResultsAsync();

foreach (TestResult step in results.Steps)
{
    // step.TestType     -> Acw, Dcw, Ir, Ground, TouchCurrent, Power, ...
    // step.Status       -> Pass, FailUpper, FailLower, ArcFailure, ...
    // step.MeasuredValue / step.Unit
    // step.RawResponse  -> cihazdan gelen ham yanıt (debug için her zaman dolu)
}

// Sadece AİNUO'da native desteklenir: tüm adımların ortak sonucu.
// OMNIA'da bu kavram yok, GroupTestStatus.Unmeasured döner.
GroupTestStatus overall = results.GroupStatus;
```

Tek bir adımı okumak için:

```csharp
TestResult step3 = await adapter.ReadStepAsync(3);
```

> Not: Adım numaraları iki markada da 1'den başlar. AİNUO cihazı adımları 0'dan
> numaralar (`RD 0?` = 1. adım); adaptör bu dönüşümü kendisi yapar. AİNUO'da adım
> numarası yürütme sırasıdır; OMNIA'da dosyadaki kayıtlı sıradır (yürütme sırası değil).
>
> Adaptörler komutları kendi içinde sıraya alır: periyodik sorgu ile START/RESET aynı
> anda çağrılsa bile seri porta tek komut gider.

### Bölümlü test (START → N adım → WAIT → START → M adım)

`SegmentedTestRunner`, cihaz programını START ile başlatılan bölümler halinde yürütür ve
her bölümün bittiğini o bölüme düşen adımların durumundan anlar. Waiting adımları
sayılmaz. İlk kalan adımda bölüm biter ve cihaza RESET gönderilir.

```csharp
var runner = new SegmentedTestRunner(adapter);           // varsayılan sorgu aralığı 500 ms

await runner.BeginProductAsync();                         // yeni ürün: RESET + takip sıfırlanır
SegmentResult first = await runner.RunSegmentAsync(3, TimeSpan.FromSeconds(60), progress);
if (first.IsPassed)
{
    SegmentResult second = await runner.RunSegmentAsync(1, TimeSpan.FromSeconds(30), progress);
}

// first.Outcome: Passed / Failed / Aborted / TimedOut / StepCountMismatch / CommunicationError
// first.Steps, first.FailedStep, first.PassedSteps, first.CompletedSteps
```

Bölüm bitince adımlar `RD n?` ile tek tek yeniden okunur (`ReadStepDetailsOnFinish`,
varsayılan açık); AİNUO'da çıkış değeri ve geçen süre yalnızca bu sorguyla gelir.
TEST'ten hemen sonraki sorgu önceki ürünün sonucunu döndürebileceği için bölüm, cihazın
çalıştığı en az bir kez görülmeden bitmiş sayılmaz.

### 5. Cihaz durumunu sorgulayın

```csharp
DeviceStatus status = await adapter.GetStatusAsync();
// status.IsConnected, status.IsTestRunning
// status.DeviceIdentity -> sadece OMNIA'da *IDN? ile doldurulur, AİNUO'da null'dur
```

### 6. Bağlantıyı kapatın

```csharp
await adapter.DisconnectAsync();
adapter.Dispose(); // veya adaptörü `using` bloğunda kullanın
```

## Hata Yönetimi

Zaman aşımı, bozuk/eksik yanıt veya beklenmeyen handshake durumlarında kütüphane
sessizce yutmaz; `DeviceCommunicationException` fırlatır. `RawResponse` alanı, varsa
cihazdan gelen ham veriyi taşır:

```csharp
try
{
    await adapter.StartTestAsync();
}
catch (DeviceCommunicationException ex)
{
    logger.LogError(ex, "Cihaz komutu başarısız: {Raw}", ex.RawResponse);
}
```

## Loglama

Kütüphane somut bir logger'a değil `Microsoft.Extensions.Logging.Abstractions`
paketindeki `ILogger<T>` soyutlamasına bağımlıdır (Framework ve Core'da ortak çalışır):

```csharp
using Microsoft.Extensions.Logging;

ILoggerFactory loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
IDeviceAdapter adapter = DeviceAdapterFactory.Create(DeviceBrand.Ainuo, loggerFactory);
```

Logger verilmezse `NullLogger` kullanılır, herhangi bir hata oluşmaz.

## Test Etme

```bash
dotnet test
```

Adaptörlerin parse/handshake mantığı, gerçek cihaza bağlanmadan `FakeTransport` ile
doğrulanır (bkz. `Electrical_Test_Device_Communication_Dll.Tests`). Test verileri AN16
Appendix B ve OMNIA2 §7.4.6 kılavuzlarındaki gerçek örnek yanıtlardan alınmıştır.

## Bilinen Sınırlamalar

- **AİNUO AN16 yalnızca RS232 destekler.** Ethernet sahada denendi, çalışmadı;
  `AinuoAdapter`'a `TcpConnectionOptions` verilirse `NotSupportedException` fırlatılır.
- **OMNIA sahada henüz doğrulanmadı (YAPILACAK).** Adaptör sadece kılavuz örnekleriyle
  birim testlerinden geçti; RS232 ve Ethernet bağlantılarının ikisi de gerçek cihazla
  denenmeli. Detay: [CLAUDE.md](CLAUDE.md) Bölüm 4.3.
- AİNUO paralel test yanıtı (iki istasyon aynı anda + touch current/power'a özgü ek
  alanlar) parse edilmez; `RawResponse` içinde ham veri korunur.
- OMNIA `RD`/`TD?` yanıtındaki 2-4. metre değerleri (ACW testi 4 metre döner) şu an
  modellenmiyor — sadece ilk metre `TestResult.MeasuredValue`'ya yazılır.
- OMNIA barkod modu (Serial#/Product# ek alanları) desteklenmiyor.
- `StartTestAsync`/`StopTestAsync` komut string'leri (`TEST`/`RESET`) her iki cihaz
  manuelinde de doğrulanmıştır; ancak dosya/adım ayarlama (`SET-*`, `ADD`, `FN`, `FS`
  vb.) komutları bu sürümde implemente edilmemiştir.
