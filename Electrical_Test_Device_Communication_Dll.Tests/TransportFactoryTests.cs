using System;
using Electrical_Test_Device_Communication_Dll.Models;
using Electrical_Test_Device_Communication_Dll.Transport;
using Xunit;

namespace Electrical_Test_Device_Communication_Dll.Tests
{
    public class TransportFactoryTests
    {
        [Fact]
        public void Create_SerialOptions_ReturnsSerialPortTransport()
        {
            var transport = TransportFactory.Create(new SerialConnectionOptions { PortName = "COM1" });

            Assert.IsType<SerialPortTransport>(transport);
        }

        [Fact]
        public void Create_TcpOptions_ReturnsTcpTransport()
        {
            var transport = TransportFactory.Create(new TcpConnectionOptions { Host = "127.0.0.1" });

            Assert.IsType<TcpTransport>(transport);
        }

        [Fact]
        public void Create_Null_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => TransportFactory.Create(null));
        }

        [Fact]
        public void TcpConnectionOptions_DefaultsToOmniaEthernetCardPort()
        {
            Assert.Equal(10001, new TcpConnectionOptions().Port);
        }

        [Fact]
        public void TcpTransport_WithoutHost_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => new TcpTransport(new TcpConnectionOptions()));
        }
    }
}
