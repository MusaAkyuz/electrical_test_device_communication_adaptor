using System;
using System.Threading;
using System.Threading.Tasks;
using Electrical_Test_Device_Communication_Dll.Models;

namespace Electrical_Test_Device_Communication_Dll.Abstractions
{
    /// <summary>
    /// Üst katman uygulama kodunun hangi cihaz markasıyla konuştuğunu bilmesine gerek
    /// kalmadan test başlatma, durdurma ve sonuç okuma işlemlerini yapabilmesini sağlayan
    /// ortak arayüz (Adapter Pattern).
    /// </summary>
    public interface IDeviceAdapter : IDisposable
    {
        Task ConnectAsync(DeviceConnectionOptions options, CancellationToken ct = default);
        Task DisconnectAsync(CancellationToken ct = default);

        Task StartTestAsync(CancellationToken ct = default);
        Task StopTestAsync(CancellationToken ct = default);

        Task<TestResultSet> ReadAllResultsAsync(CancellationToken ct = default);
        Task<TestResult> ReadStepAsync(int stepNumber, CancellationToken ct = default);

        Task<DeviceStatus> GetStatusAsync(CancellationToken ct = default);
    }
}
