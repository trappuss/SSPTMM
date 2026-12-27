using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using TCFModManager.Core.Services;
using Xunit;

namespace TCFModManager.Core.Tests;

// Fork (1.5.3): whose server answers, with two SPT folders.
public sealed class ListeningProcessTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ssptmm-port-" + Guid.NewGuid().ToString("N"));

    public ListeningProcessTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(Path.Combine(_root, "link"))) Directory.Delete(Path.Combine(_root, "link"));
        Directory.Delete(_root, recursive: true);
    }

    // On this PC's own address only: listening on all of them makes Windows Firewall ask.
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public void The_program_listening_is_found(string ip)
    {
        var listener = new TcpListener(IPAddress.Parse(ip), 0);
        listener.Start();
        var address = listener.LocalEndpoint.ToString()!;

        Assert.Equal(Environment.ProcessId, ListeningProcess.At(address));

        listener.Stop();
        Assert.Null(ListeningProcess.At(address));
    }

    [Fact]
    public void One_on_the_address_itself_answers_before_one_on_all_of_them()
    {
        static (IPEndPoint, int) On(string ip, int port, int id) => (new IPEndPoint(IPAddress.Parse(ip), port), id);
        var wanted = IPEndPoint.Parse("127.0.0.1:6969");

        Assert.Equal(3, ListeningProcess.Answering(wanted, [On("::", 6969, 1), On("0.0.0.0", 6969, 2), On("127.0.0.1", 6969, 3)]));
        Assert.Equal(2, ListeningProcess.Answering(wanted, [On("::", 6969, 1), On("0.0.0.0", 6969, 2)]));
        Assert.Equal(1, ListeningProcess.Answering(wanted, [On("::", 6969, 1)]));
        Assert.Null(ListeningProcess.Answering(wanted, [On("127.0.0.1", 6970, 1), On("192.0.2.1", 6969, 2), On("::1", 6969, 3)]));
    }

    [Fact]
    public void An_address_that_is_none_has_no_program() => Assert.Null(ListeningProcess.At("not an address"));

    [Fact]
    public void A_process_path_is_read()
    {
        using var self = Process.GetCurrentProcess();
        Assert.Equal(self.MainModule!.FileName, ListeningProcess.PathOf(Environment.ProcessId), ignoreCase: true);
    }

    [Theory]
    [InlineData("SPT.Server", @"C:\Other\SPT_Runtime\SPT.Server.exe", true)]
    [InlineData("spt.server", @"C:\This\SPT_Runtime\SPT.Server.exe", false)]
    [InlineData("SPT.Server", null, false)]              // its folder can't be told
    [InlineData("wslrelay", @"C:\Windows\wslrelay.exe", false)] // a server in WSL or a container
    public void Only_an_SPT_server_of_another_folder_is_another_ones(string name, string? path, bool another) =>
        Assert.Equal(another, SptLaunchService.IsAnotherServer(name, path, @"C:\This\SPT_Runtime\SPT.Server.exe"));

    [Fact]
    public void A_folder_opened_through_a_junction_is_the_same_one()
    {
        var real = Directory.CreateDirectory(Path.Combine(_root, "real")).FullName;
        var exe = Path.Combine(real, "SPT.Server.exe");
        File.WriteAllText(exe, "");
        File.WriteAllText(Path.Combine(_root, "SPT.Server.exe"), "");
        var link = Path.Combine(_root, "link");
        using (var made = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{real}\"") { CreateNoWindow = true, UseShellExecute = false })!)
            made.WaitForExit();

        Assert.True(File.Exists(Path.Combine(link, "SPT.Server.exe")));
        Assert.False(SptLaunchService.IsAnotherServer("SPT.Server", exe, Path.Combine(link, "SPT.Server.exe")));
        Assert.True(SptLaunchService.IsAnotherServer("SPT.Server", exe, Path.Combine(_root, "SPT.Server.exe")));
    }
}
