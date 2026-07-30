using System;

namespace Electrical_Test_Device_Communication_Dll.Exceptions
{
    /// <summary>
    /// Cihazla haberleşme, zaman aşımı veya yanıt ayrıştırma (parse) hatalarında fırlatılır.
    /// Bozuk/eksik yanıtlar sessizce yutulmamalı, RawResponse teşhis için taşınmalıdır.
    /// </summary>
    public class DeviceCommunicationException : Exception
    {
        public string RawResponse { get; }

        public DeviceCommunicationException(string message, string rawResponse = null)
            : base(message)
        {
            RawResponse = rawResponse;
        }

        public DeviceCommunicationException(string message, Exception innerException, string rawResponse = null)
            : base(message, innerException)
        {
            RawResponse = rawResponse;
        }
    }
}
