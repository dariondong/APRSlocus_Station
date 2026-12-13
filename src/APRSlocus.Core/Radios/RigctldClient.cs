using System.Net.Sockets;
using System.Text;

namespace APRSlocus.Core.Radios;

/// <summary>
/// 极简 Hamlib rigctld 客户端。通过 rigctld 的文本协议控制 PTT、频率和模式，
/// 不直接依赖 Hamlib 原生 DLL，便于用户自行选择 Hamlib 版本与电台驱动。
/// </summary>
public sealed class RigctldClient
{
    public RigctldClient(string? host = "127.0.0.1", int port = 4532)
    {
        Host = string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim();
        Port = port is > 0 and <= 65535 ? port : 4532;
    }

    public string Host { get; }
    public int Port { get; }

    public bool SetPtt(bool on, out string? error) =>
        Send(on ? "T 1" : "T 0", out _, out error);

    public bool SetFrequency(long frequencyHz, out string? error) =>
        Send($"F {frequencyHz}", out _, out error);

    public bool SetMode(string mode, out string? error) =>
        Send($"M {(string.IsNullOrWhiteSpace(mode) ? "FM" : mode.Trim())} 0", out _, out error);

    public bool Apply(long frequencyHz, string mode, out string? error)
    {
        if (!SetFrequency(frequencyHz, out error)) return false;
        return SetMode(mode, out error);
    }

    /// <summary>发送一条 rigctld 命令并读取一行响应。</summary>
    public bool Send(string command, out string response, out string? error)
    {
        response = "";
        error = null;
        try
        {
            using var client = new TcpClient();
            var connect = client.ConnectAsync(Host, Port);
            if (!connect.Wait(TimeSpan.FromMilliseconds(1500)))
            {
                error = "连接超时";
                return false;
            }

            using var stream = client.GetStream();
            stream.ReadTimeout = 1500;
            stream.WriteTimeout = 1500;

            var payload = Encoding.ASCII.GetBytes(command + "\n");
            stream.Write(payload, 0, payload.Length);
            stream.Flush();

            var buffer = new byte[256];
            var read = stream.Read(buffer, 0, buffer.Length);
            response = read <= 0 ? "" : Encoding.ASCII.GetString(buffer, 0, read).Trim();

            if (response.StartsWith("RPRT", StringComparison.OrdinalIgnoreCase))
            {
                if (response.Equals("RPRT 0", StringComparison.OrdinalIgnoreCase)) return true;
                error = response;
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
