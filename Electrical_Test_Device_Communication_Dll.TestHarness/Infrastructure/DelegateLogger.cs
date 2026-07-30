using System;
using Microsoft.Extensions.Logging;

namespace Electrical_Test_Device_Communication_Dll.TestHarness.Infrastructure
{
    /// <summary>
    /// Adaptörlerin ILogger&lt;T&gt; üzerinden yazdığı mesajları arayüzdeki log
    /// penceresine yönlendirir. Adaptörlerin yuttuğu (exception fırlatmadan
    /// LogWarning'e düşen) durumların da görünür olmasını sağlar.
    /// </summary>
    public sealed class DelegateLogger<T> : ILogger<T>
    {
        private readonly Action<LogLevel, string, Exception> _write;

        public DelegateLogger(Action<LogLevel, string, Exception> write)
        {
            _write = write ?? throw new ArgumentNullException(nameof(write));
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception exception,
            Func<TState, Exception, string> formatter)
        {
            if (formatter == null)
            {
                return;
            }

            _write(logLevel, formatter(state, exception), exception);
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new NullScope();

            private NullScope()
            {
            }

            public void Dispose()
            {
            }
        }
    }
}
