using System.Net;
using System.Net.Sockets;
using System.Text;
using APRSlocus.Core.Radios;
using Xunit;

namespace APRSlocus.Tests;

public class RigctldClientTests
{
    [Fact]
    public async Task SetPtt_SendsHamlibPttCommand()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string? command = null;

        var server = Task.Run(() =>
        {
            using var client = listener.AcceptTcpClient();
            using var stream = client.GetStream();
            var buffer = new byte[64];
            var read = stream.Read(buffer, 0, buffer.Length);
            command = Encoding.ASCII.GetString(buffer, 0, read).Trim();
            var reply = Encoding.ASCII.GetBytes("RPRT 0\n");
            stream.Write(reply, 0, reply.Length);
        });

        var rig = new RigctldClient("127.0.0.1", port);
        var ok = rig.SetPtt(true, out var error);
        await server.WaitAsync(TimeSpan.FromSeconds(4));
        listener.Stop();

        Assert.True(ok, error);
        Assert.Equal("T 1", command);
    }
}
