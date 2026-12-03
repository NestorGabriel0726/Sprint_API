using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32.SafeHandles;
using MySqlConnector;
using SistemaBancario.Api.Data;

namespace SistemaBancario.Api.Development;

internal sealed class DemoDatabase : IAsyncDisposable
{
    private const string Database = "sprint_api";
    private readonly FileStream _runLock;
    private Process? _server;
    private SafeFileHandle? _windowsJob;
    private string? _shutdownConnection;

    private DemoDatabase(FileStream runLock) => _runLock = runLock;

    internal static async Task<DemoDatabase?> Start(WebApplication app)
    {
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Banco")))
            return null; // Banco externo: o seu ciclo de vida e suas migrations não são alterados.

        if (app.Environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("O teste deve fornecer ConnectionStrings:Banco.");

        if (app.Configuration.GetValue<bool?>("SprintDemo:Enabled") == false)
            throw new InvalidOperationException("Defina ConnectionStrings:Banco ou habilite a demonstração local.");

        var location = app.Configuration["SprintDemo:DataPath"];
        var folder = Path.GetFullPath(string.IsNullOrWhiteSpace(location)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sprint_API", "Demo")
            : location);
        Directory.CreateDirectory(folder);

        FileStream runLock;
        try { runLock = new FileStream(Path.Combine(folder, "executando.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex) { throw new InvalidOperationException("A demonstração já está aberta, ou sua pasta está ocupada. Feche a outra instância e tente novamente.", ex); }

        var demo = new DemoDatabase(runLock);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(12));
            var ct = timeout.Token;
            var home = await MySqlPortable.Prepare(folder, app.Configuration["SprintDemo:MySqlHome"], app.Logger, ct);
            var executable = MySqlPortable.Executable(home);
            var data = Path.Combine(folder, "dados");
            var log = Path.Combine(folder, "mysql.log");
            var messages = OperatingSystem.IsWindows() ? Path.Combine(home, "share") : Path.Combine(home, "share", "mysql-8.4");
            if (!Directory.Exists(data))
            {
                app.Logger.LogInformation("Criando o banco MySQL privado da demonstração.");
                var emptyData = Path.Combine(folder, "dados-" + Guid.NewGuid().ToString("N"));
                try
                {
                    using var init = Launch(executable, home, "--no-defaults", "--initialize-insecure",
                        "--basedir=" + home, "--datadir=" + emptyData, "--log-error=" + log, "--lc-messages-dir=" + messages);
                    using var stopInit = ct.Register(() => Kill(init));
                    await init.WaitForExitAsync(ct);
                    CheckExit(init, log);
                    Directory.Move(emptyData, data);
                }
                finally
                {
                    if (Directory.Exists(emptyData)) Directory.Delete(emptyData, recursive: true);
                }
            }

            var password = RandomHex();
            var rootPassword = RandomHex();
            var stopPassword = RandomHex();
            var initFile = Path.Combine(folder, "preparar-" + Guid.NewGuid().ToString("N") + ".sql");
            var sql = string.Join('\n',
                $"ALTER USER 'root'@'localhost' IDENTIFIED BY '{rootPassword}';",
                $"CREATE DATABASE IF NOT EXISTS `{Database}` CHARACTER SET utf8mb4;",
                $"CREATE USER IF NOT EXISTS 'sprint_api'@'127.0.0.1' IDENTIFIED BY '{password}';",
                $"ALTER USER 'sprint_api'@'127.0.0.1' IDENTIFIED BY '{password}';",
                $"GRANT ALL PRIVILEGES ON `{Database}`.* TO 'sprint_api'@'127.0.0.1';",
                $"CREATE USER IF NOT EXISTS 'sprint_stop'@'127.0.0.1' IDENTIFIED BY '{stopPassword}';",
                $"ALTER USER 'sprint_stop'@'127.0.0.1' IDENTIFIED BY '{stopPassword}';",
                "GRANT SHUTDOWN ON *.* TO 'sprint_stop'@'127.0.0.1';",
                "");
            try
            {
                await File.WriteAllTextAsync(initFile, sql, ct);
                var port = FreePort();
                var args = new List<string>
                {
                    "--no-defaults", "--basedir=" + home, "--datadir=" + data, "--lc-messages-dir=" + messages,
                    "--log-error=" + log, "--pid-file=" + Path.Combine(folder, "mysql.pid"),
                    "--init-file=" + initFile, "--bind-address=127.0.0.1", "--port=" + port,
                    "--skip-name-resolve", "--mysqlx=OFF", "--secure-file-priv=NULL",
                    "--persisted-globals-load=OFF", "--skip-log-bin", "--innodb-buffer-pool-size=64M", "--max-connections=24"
                };
                if (!OperatingSystem.IsWindows()) args.Add("--socket=");
                demo._server = Launch(executable, home, [.. args]);
                demo._windowsJob = WindowsProcessScope.Track(demo._server);
                demo._shutdownConnection = BuildConnection(port, "sprint_stop", stopPassword, false);
                var connection = BuildConnection(port, "sprint_api", password, true);

                using var readiness = CancellationTokenSource.CreateLinkedTokenSource(ct);
                readiness.CancelAfter(TimeSpan.FromSeconds(90));
                while (true)
                {
                    readiness.Token.ThrowIfCancellationRequested();
                    if (demo._server.HasExited)
                    {
                        CheckExit(demo._server, log);
                        throw new InvalidOperationException($"MySQL encerrou antes de abrir a conexão. Consulte {log}.");
                    }
                    try
                    {
                        await using var probe = new MySqlConnection(connection);
                        await probe.OpenAsync(readiness.Token);
                        break;
                    }
                    catch (MySqlException) when (!readiness.IsCancellationRequested)
                    {
                        await Task.Delay(350, readiness.Token);
                    }
                }
                app.Configuration["ConnectionStrings:Banco"] = connection;
                if (string.IsNullOrWhiteSpace(app.Configuration["Jwt:Secret"]))
                    app.Configuration["Jwt:Secret"] = RandomHex();
            }
            finally { File.Delete(initFile); }

            await using (var scope = app.Services.CreateAsyncScope())
            {
                app.Logger.LogInformation("Aplicando as migrations da API no banco de demonstração.");
                await scope.ServiceProvider.GetRequiredService<BancoDbContext>().Database.MigrateAsync(ct);
            }
            return demo;
        }
        catch
        {
            await demo.DisposeAsync();
            throw;
        }
    }

    private static string BuildConnection(int port, string user, string password, bool database) =>
        new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = (uint)port, UserID = user, Password = password,
            Database = database ? Database : "", ConnectionTimeout = 2,
            SslMode = MySqlSslMode.Required, Pooling = database
        }.ConnectionString;

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static string RandomHex() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static Process Launch(string exe, string home, params string[] args)
    {
        var start = new ProcessStartInfo(exe) { WorkingDirectory = home, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return Process.Start(start) ?? throw new InvalidOperationException("Não foi possível iniciar o MySQL portátil.");
    }

    private static void CheckExit(Process process, string log)
    {
        if (process.ExitCode == 0) return;
        var extra = process.ExitCode == unchecked((int)0xC0000135) ? " Instale o Microsoft Visual C++ Redistributable x64." : "";
        throw new InvalidOperationException($"MySQL encerrou com código {process.ExitCode}. Consulte {log}.{extra}");
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_server is { } server)
            {
                if (!server.HasExited && _shutdownConnection is not null)
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                    try
                    {
                        await using var connection = new MySqlConnection(_shutdownConnection);
                        await connection.OpenAsync(timeout.Token);
                        await using var stop = new MySqlCommand("SHUTDOWN", connection);
                        await stop.ExecuteNonQueryAsync(timeout.Token);
                        await server.WaitForExitAsync(timeout.Token);
                    }
                    catch (Exception ex) when (ex is MySqlException or OperationCanceledException) { }
                }
                Kill(server);
                try { await server.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4)); }
                catch (TimeoutException) { }
                server.Dispose();
            }
        }
        finally { _windowsJob?.Dispose(); _runLock.Dispose(); }
    }
}
