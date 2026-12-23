# Electrical Test Device Communication Adaptor

Farklı marka elektriksel güvenlik test cihazlarıyla (AİNUO AN16 serisi, Associated
Research OMNIA / OMNIA II) haberleşen, tek bir ortak arayüz (`IDeviceAdapter`) sunan
`netstandard2.0` sınıf kütüphanesi. Hem .NET Framework 4.7.2+ hem de .NET Core / .NET 5-10
projelerinden referans verilebilir.

Üst katman uygulama kodu hangi cihazla konuştuğunu bilmez: test başlatma, durdurma, sonuç
okuma ve cihaz durumu sorgulama aynı metotlarla yapılır. Cihaza özgü komutlar, handshake,
adım numaralandırma farkları ve ham durum kodları adaptörlerin içinde kalır ve ortak
`TestResult` / `TestStatus` modeline normalize edilir (Adapter + Factory pattern).

Protokol detayları ve tasarım kararları için bkz. [CLAUDE.md](CLAUDE.md) ve
[`Adapters/DataSheets/`](Electrical_Test_Device_Communication_Dll/Adapters/DataSheets/)
altındaki cihaz kılavuzları.

## Desteklenen Cihazlar

| Cihaz | RS232 | Ethernet (TCP) | Saha durumu |
|---|---|---|---|
| AİNUO AN16 serisi | ✅ | ❌ Desteklenmiyor | RS232 sahada kullanılıyor |
| Associated Research OMNIA / OMNIA II | ✅ | ✅ (Opsiyon 09 Ethernet kartı, port 10001) | ⚠️ Sadece kılavuz örnekleriyle birim testinden geçti, gerçek cihazda doğrulanmadı |

## Özellikler

- **Tek arayüz:** `IDeviceAdapter` — `ConnectAsync`, `StartTestAsync`, `StopTestAsync`,
  `ReadAllResultsAsync`, `ReadStepAsync`, `GetStatusAsync`.
- **Taşıma katmanından bağımsız:** `SerialConnectionOptions` verilirse RS232,
  `TcpConnectionOptions` verilirse Ethernet kullanılır; adaptör farkı bilmez.
- **Normalize sonuç modeli:** AİNUO'nun 0-48 arası ayrık kodları ve OMNIA'nın metre tabanlı
  durumları ortak `TestStatus` enum'una, oradan da `TestStepPhase`'e
  (`NotStarted` / `InProgress` / `Passed` / `Failed` …) map'lenir.
- **OMNIA'da tüm adımları okuma emülasyonu:** OMNIA'da native `TD?` sadece aktif adımı
  döner; adaptör adım sayısını öğrenip her adımı `RD n?` ile okuyarak tek liste döner.
- **Bölümlü test yürütücüsü:** `SegmentedTestRunner` ile `START → N adım → WAIT → START → M adım`
  akışı, zaman aşımı, ilerleme bildirimi ve otomatik/manuel RESET yönetimi.
- **Komut serileştirme:** Periyodik sorgu ile START/RESET aynı anda çağrılsa bile seri
  porta tek seferde tek komut gider.
- **Ham veri saklama:** Her `TestResult.RawResponse` cihazdan gelen ham yanıtı taşır.
- **Bağımlılıksız:** Somut DI container'a veya logger'a bağımlı değil; sadece
  `ILogger<T>` soyutlaması. Tüm `await`'lerde `ConfigureAwait(false)` (eski ASP.NET'te
  deadlock yok).

## Repo Yapısı

```
Electrical_Test_Device_Communication_Dll/            netstandard2.0 kütüphane
  Abstractions/   IDeviceAdapter, ITransport
  Adapters/       AinuoAdapter, OmniaAdapter, DataSheets/ (cihaz kılavuzları)
  Execution/      SegmentedTestRunner
  Factory/        DeviceAdapterFactory, DeviceBrand
  Models/         TestResult, TestResultSet, TestStatus, TestStepPhase, TestType,
                  DeviceStatus, GroupTestStatus, SegmentResult,
                  DeviceConnectionOptions (soyut), SerialConnectionOptions, TcpConnectionOptions
  Transport/      SerialPortTransport, TcpTransport, TransportFactory
  Exceptions/     DeviceCommunicationException

Electrical_Test_Device_Communication_Dll.Tests/       xUnit, net472 + net8.0, FakeTransport ile
Electrical_Test_Device_Communication_Dll.TestHarness/ WinForms (net8.0-windows) saha test aracı
```

## Gereksinimler

- Kütüphane: `netstandard2.0` (C# 8.0)
- Bağımlılıklar: `System.IO.Ports` 8.0.0, `Microsoft.Extensions.Logging.Abstractions` 8.0.2
- Test projesi: `net472` + `net8.0` (xUnit)
- TestHarness: `net8.0-windows` (WinForms)

> `System.IO.Ports` .NET Core/5+'ta ayrı paket olarak gelir ve Windows dışında davranış
> farkları olabilir. Kütüphane Windows ortamı için test edilmiştir.

## Projeye Ekleme

### NuGet paketi (önerilen)

```bash
dotnet pack Electrical_Test_Device_Communication_Dll\Electrical_Test_Device_Communication_Dll.csproj -c Release -o ./nupkg
dotnet nuget push ./nupkg/*.nupkg --source <yerel-veya-kurumsal-feed-url>
```

Tüketici projede:

```bash
dotnet add package Electrical_Test_Device_Communication_Dll --source <feed-url>
```

### Proje referansı (aynı çözüm ağacında)

```bash
dotnet add <TüketiciProje>.csproj reference "..\Electrical_Test_Device_Communication_Dll\Electrical_Test_Device_Communication_Dll.csproj"
```

### Derlenmiş DLL (sadece hızlı deneme)

```bash
dotnet build Electrical_Test_Device_Communication_Dll\Electrical_Test_Device_Communication_Dll.csproj -c Release
```

Çıktı: `bin\Release\netstandard2.0\Electrical_Test_Device_Communication_Dll.dll`. Bu yöntemde
versiyon takibi olmadığı için kalıcı kullanımda NuGet tercih edilmeli.

## Hızlı Başlangıç

```csharp
using Electrical_Test_Device_Communication_Dll.Abstractions;
using Electrical_Test_Device_Communication_Dll.Factory;
using Electrical_Test_Device_Communication_Dll.Models;

var options = new SerialConnectionOptions
{
    PortName = "COM3",
    BaudRate = 38400,               // AN16 varsayılanı 38400; OMNIA sabit 9600
    Handshake = HandshakeMode.None  // OMNIA için HandshakeMode.AckNak
};

using IDeviceAdapter adapter = DeviceAdapterFactory.Create(DeviceBrand.Ainuo); // veya DeviceBrand.Omnia

await adapter.ConnectAsync(options);
await adapter.StartTestAsync();

TestResultSet results = await adapter.ReadAllResultsAsync();
foreach (TestResult step in results.Steps)
{
    Console.WriteLine($"Adım {step.Step}: {step.TestType} -> {step.Status} ({step.MeasuredValue}{step.Unit})");
}

await adapter.StopTestAsync();
await adapter.DisconnectAsync();
```

## Kullanım — Adım Adım

### 1. Bağlantı ayarları

RS232:

```csharp
var serial = new SerialConnectionOptions
{
    PortName = "COM3",
    BaudRate = 9600,              // AN16: 9600/19200/38400; OMNIA: 9600
    DataBits = 8,
    StopBits = StopBits.One,
    Parity = Parity.None,
    Timeout = TimeSpan.FromSeconds(5),
    Handshake = HandshakeMode.AckNak   // OMNIA; AİNUO'da None
};
```

Ethernet (yalnızca OMNIA):

```csharp
var tcp = new TcpConnectionOptions
{
    Host = "192.168.1.50",
    Port = 10001,                          // OMNIA Ethernet kartı varsayılanı
    ConnectTimeout = TimeSpan.FromSeconds(5),
    Timeout = TimeSpan.FromSeconds(5),
    Handshake = HandshakeMode.AckNak
};
```

Ayarların kaynağı (appsettings.json, app.config, sabit değer) çağıran tarafın
sorumluluğundadır; kütüphane sadece bu POCO'ları kabul eder. `AinuoAdapter`'a
`TcpConnectionOptions` verilirse `NotSupportedException` fırlatılır.

### 2. Test başlatma / durdurma

```csharp
await adapter.StartTestAsync();  // "TEST"
await adapter.StopTestAsync();   // "RESET" — çalışan testi iptal eder, arızayı sıfırlar
```

### 3. Sonuç okuma

```csharp
TestResultSet results = await adapter.ReadAllResultsAsync();
// results.Steps        -> her adım için TestResult
// results.GroupStatus  -> AİNUO'da tüm adımların ortak sonucu; OMNIA'da GroupTestStatus.Unmeasured

TestResult step3 = await adapter.ReadStepAsync(3);
// step3.TestType, step3.Status, step3.MeasuredValue, step3.Unit,
// step3.OutputValue, step3.ElapsedTime, step3.RawResponse

TestStepPhase phase = step3.Status.GetPhase(); // NotStarted / InProgress / Passed / Failed ...
```

> **Adım numaraları her iki markada da 1'den başlar.** AİNUO cihazı adımları 0'dan
> numaralar (`RD 0?` = 1. adım); adaptör dönüşümü kendisi yapar. AİNUO'da adım numarası
> yürütme sırasıdır, OMNIA'da dosyadaki kayıtlı sıradır.
>
> AİNUO'da kılavuz tablosunda olmayan bir sonuç kodu gelirse durum
> `TestStatus.UnrecognizedCode` olur ve kaldı (`Failed`) sayılır. Sahada test edilmemiş
> adımlar için gelen `-1` kodu `NotTested` olarak yorumlanır. LC (kaçak akım) testinin
> G-L / G-N / PH-L / PH-N ölçüm kodları (8, 9, 21, 22) `InProgress` fazındadır.

### 4. Cihaz durumu

```csharp
DeviceStatus status = await adapter.GetStatusAsync();
// status.IsConnected, status.IsTestRunning
// status.DeviceIdentity -> OMNIA'da *IDN? ile dolar, AİNUO'da null
```

### 5. Bağlantıyı kapatma

```csharp
await adapter.DisconnectAsync();
adapter.Dispose(); // veya `using`
```

## Bölümlü Test: `SegmentedTestRunner`

Cihaz programı WAIT adımlarıyla bölümlere ayrılmışsa (`START → N adım → WAIT → START → M adım`),
`SegmentedTestRunner` her bölümü START ile başlatır, adımların durumunu periyodik olarak
sorgular ve bölümün bittiğini o bölüme düşen adımlardan anlar. Waiting adımları sayılmaz.

```csharp
var runner = new SegmentedTestRunner(adapter);   // varsayılan sorgu aralığı 500 ms

await runner.BeginProductAsync();                 // yeni ürün: bölüm takibi sıfırlanır (+ RESET)
SegmentResult first = await runner.RunSegmentAsync(3, TimeSpan.FromSeconds(60), progress);
if (first.IsPassed)
{
    SegmentResult second = await runner.RunSegmentAsync(1, TimeSpan.FromSeconds(30), progress);
}

// first.Outcome: Passed / Failed / Aborted / TimedOut / StepCountMismatch / CommunicationError
// first.Steps, first.FailedStep, first.PassedSteps, first.CompletedSteps, first.Message
```

Ayarlar:

| Özellik | Varsayılan | Açıklama |
|---|---|---|
| `ReadStepDetailsOnFinish` | `true` | Bölüm bitince adımlar `RD n?` ile tek tek yeniden okunur (AİNUO'da çıkış değeri ve süre yalnızca bu sorguyla gelir). |
| `ResetWhenPassed` | `false` | Geçen bölümden sonra da RESET gönderilir. Tek bölümlü (WAIT'siz) programlar için; bölümlü çalışmada `false` kalmalı. |
| `AutoReset` | `true` | `false` ise runner cihaza kendiliğinden hiç RESET göndermez (kalan / zaman aşımı / iptal / haberleşme hatası / `BeginProductAsync` dahil); yalnızca bölüm takibi sıfırlanır. RESET'i sadece `ResetAsync()`'i açıkça çağıran gönderir (ör. PLC isteği). |

```csharp
await runner.ResetAsync(); // cihaza RESET + bölüm takibini sıfırla (AutoReset'ten bağımsız)
```

Notlar:

- İlk kalan adımda bölüm biter; `AutoReset` açıksa cihaza RESET gönderilir.
- TEST'ten hemen sonraki sorgu önceki ürünün sonucunu döndürebileceği için bölüm, cihazın
  çalıştığı en az bir kez görülmeden bitmiş sayılmaz.
- Cihaz art arda `MaxConsecutiveReadFailures` (3) sorguya cevap vermezse sonuç
  `CommunicationError` olur.

## Hata Yönetimi

Zaman aşımı, bozuk/eksik yanıt veya beklenmeyen handshake durumunda kütüphane hatayı
yutmaz; `DeviceCommunicationException` fırlatır. `RawResponse` varsa cihazdan gelen ham
veriyi taşır:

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

OMNIA'da ACK bekleme ve veri bekleme iki ayrı adımdır; ikisi de `Timeout` ile sınırlıdır.

## Loglama

```csharp
using Microsoft.Extensions.Logging;

ILoggerFactory loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
IDeviceAdapter adapter = DeviceAdapterFactory.Create(DeviceBrand.Ainuo, loggerFactory);
```

Logger verilmezse `NullLogger` kullanılır.

## Test

```bash
dotnet test
```

Adaptörlerin parse ve handshake mantığı gerçek cihaz bağlanmadan `FakeTransport` ile
doğrulanır. Test verileri AN16 Ek B ve OMNIA2 §7.4.6 kılavuzlarındaki örnek yanıtlardan
alınmıştır. Testler hem `net472` hem `net8.0` üzerinde çalışır.

### Saha testi: TestHarness

`Electrical_Test_Device_Communication_Dll.TestHarness` WinForms uygulaması, gerçek cihaza
bağlanıp komutları elle göndermek ve ham trafiği (`LoggingTransport`) izlemek için
kullanılır:

```bash
dotnet run --project Electrical_Test_Device_Communication_Dll.TestHarness
```

OMNIA saha doğrulaması için önerilen akış: bağlan → `*IDN?` → `ST?` → `RD n?` (tüm adımlar)
→ `TEST` / `RESET`.

## Bilinen Sınırlamalar

- **AİNUO AN16 yalnızca RS232 destekler.** Cihazın TCP menüsü onu TCP *client* olarak
  çalıştırıyor (MES entegrasyonu); gelen bağlantı kabul etmiyor. Sahada denendi, çalışmadı.
- **OMNIA sahada henüz doğrulanmadı.** RS232 ve Ethernet bağlantılarının ikisi de gerçek
  cihazla denenmeli ([CLAUDE.md](CLAUDE.md) Bölüm 4.3).
- AİNUO paralel test yanıtı (iki istasyon + touch current/power'a özgü ek alanlar) parse
  edilmez; ham veri `RawResponse`'ta korunur.
- OMNIA `RD`/`TD?` yanıtındaki 2-4. metre değerleri modellenmiyor; sadece ilk metre
  `MeasuredValue`'ya yazılır.
- OMNIA barkod modu (Serial#/Product# alanları) desteklenmiyor.
- Dosya/adım düzenleme komutları (`SET-*`, `ADD`, `FN`, `FS` vb.) implemente edilmedi;
  kütüphane cihazdaki hazır programı çalıştırır ve sonuçlarını okur.

## Sürüm Geçmişi

| Sürüm | Değişiklikler |
|---|---|
| 1.3.0 | `SegmentedTestRunner.AutoReset` (runner'ın kendiliğinden RESET göndermesini kapatma); AİNUO tanınmayan sonuç kodu için `TestStatus.UnrecognizedCode`; `-1` kodu `NotTested`; LC ölçüm kodları `InProgress` fazında. |
| 1.2.0 | Cihaz reset API'si (`ResetAsync`) ve `ResetWhenPassed` seçeneği. |
| 1.1.0 | `SegmentedTestRunner`, adaptör komutlarının serileştirilmesi, 1 tabanlı AİNUO adım numaraları. |
| İlk sürüm | AİNUO ve OMNIA adaptörleri, RS232 + Ethernet (OMNIA) taşıma katmanı, TestHarness. |
