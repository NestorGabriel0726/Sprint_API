using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace SistemaBancario.Api.Development;

internal static class MySqlPortable
{
    private const string Version = "8.4.13.1";
    private const string Distribution = "mysql-" + Version + "-winx64";
    private const string Sha256 = "b96b13299bd0e74deaf543ae77d7aea5dac57bfae24ae30902d8899912a43382";
    private const long Bytes = 281355352;
    private static readonly string[] Sources =
    [
        "https://cdn.mysql.com/Downloads/MySQL-8.4/" + Distribution + ".zip",
        "https://downloads.mysql.com/archives/get/p/23/file/" + Distribution + ".zip"
    ];

    internal static async Task<string> Prepare(string folder, string? customHome, ILogger logger,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(customHome))
        {
            var path = Path.GetFullPath(customHome);
            if (!File.Exists(Executable(path)))
                throw new InvalidOperationException("SprintDemo:MySqlHome deve apontar para uma instalação MySQL 8.4 com bin/mysqld.");
            return path;
        }

        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException(
                "O MySQL automático é disponibilizado no Windows com SDK x64. Em outro ambiente, configure ConnectionStrings:Banco para usar o seu MySQL.");

        var installation = Path.Combine(folder, Distribution);
        if (File.Exists(Executable(installation))) return installation;

        var temporary = Path.Combine(folder, "download-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        try
        {
            var archive = Path.Combine(temporary, Distribution + ".zip");
            logger.LogInformation("Primeira execução: baixando MySQL 8.4 do servidor oficial (aprox. 268 MiB). Aguarde.");
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            Exception? lastError = null;
            foreach (var source in Sources)
            {
                try
                {
                    using var response = await http.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                    response.EnsureSuccessStatusCode();
                    if (response.RequestMessage?.RequestUri is not { Scheme: "https" } finalUri ||
                        finalUri.Host is not ("cdn.mysql.com" or "downloads.mysql.com"))
                        throw new InvalidDataException("O download não veio de um servidor oficial do MySQL.");

                    if (response.Content.Headers.ContentLength is long size && size != Bytes)
                        throw new InvalidDataException("O tamanho do pacote oficial do MySQL não corresponde ao esperado.");
                    await using (var target = File.Create(archive))
                    await using (var stream = await response.Content.ReadAsStreamAsync(cancellationToken))
                    {
                        var buffer = new byte[128 * 1024];
                        long total = 0;
                        int count;
                        while ((count = await stream.ReadAsync(buffer, cancellationToken)) > 0)
                        {
                            total += count;
                            if (total > Bytes) throw new InvalidDataException("O pacote excedeu o tamanho esperado.");
                            await target.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                        }
                        if (total != Bytes) throw new InvalidDataException("Download do pacote incompleto.");
                    }
                    await using (var input = File.OpenRead(archive))
                    {
                        var hash = Convert.ToHexString(await SHA256.HashDataAsync(input, cancellationToken));
                        if (!hash.Equals(Sha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("O SHA-256 do MySQL baixado não corresponde ao pacote verificado.");
                    }
                    lastError = null;
                    break;
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested && ex is HttpRequestException or IOException)
                {
                    lastError = ex;
                }
            }
            if (lastError is not null)
                throw new InvalidOperationException("Não foi possível baixar e verificar o MySQL. Confira a conexão com a internet e tente novamente.", lastError);

            var extracted = Path.Combine(temporary, "extracted");
            logger.LogInformation("Preparando o MySQL portátil.");
            ZipFile.ExtractToDirectory(archive, extracted);
            var candidate = Directory.EnumerateDirectories(extracted).SingleOrDefault()
                ?? throw new InvalidDataException("O pacote do MySQL não tem o diretório esperado.");
            if (!File.Exists(Executable(candidate))) throw new InvalidDataException("O pacote não contém mysqld.exe.");
            Directory.Move(candidate, installation);
            return installation;
        }
        finally
        {
            try { Directory.Delete(temporary, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static string Executable(string home) =>
        Path.Combine(home, OperatingSystem.IsWindows() ? "bin" : "sbin",
            OperatingSystem.IsWindows() ? "mysqld.exe" : "mysqld");
}
