using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Yozh.Core;

namespace Yozh.Models
{
    /// <summary>
    /// Скачивание модели. Идёт во временный файл .part; если связь оборвалась или пользователь
    /// отменил, при следующей попытке скачивание продолжится с того же места.
    /// </summary>
    internal static class ModelDownloader
    {
        private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

        private static readonly Lazy<HttpClient> Http = new Lazy<HttpClient>(() =>
        {
            var client = new HttpClient();
            client.Timeout = Timeout.InfiniteTimeSpan;   // время ограничиваем сами, по «молчанию» канала
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Yozh/" + AppInfo.Version);
            return client;
        });

        /// <summary>progress(скачано, всего); «всего» может быть 0, если сервер не сообщил размер.</summary>
        public static Task DownloadAsync(ModelInfo model, Action<long, long> progress, CancellationToken ct)
        {
            return DownloadCoreAsync(model, progress, ct, true);
        }

        private static async Task DownloadCoreAsync(ModelInfo model, Action<long, long> progress, CancellationToken ct, bool allowRestart)
        {
            Directory.CreateDirectory(AppPaths.ModelsDir);
            string finalPath = ModelStore.PathOf(model);
            string partPath = finalPath + ".part";

            long existing = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
            EnsureFreeSpace(model, existing);

            using (var request = new HttpRequestMessage(HttpMethod.Get, model.Url))
            {
                if (existing > 0) request.Headers.Range = new RangeHeaderValue(existing, null);

                using (HttpResponseMessage response = await Http.Value.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                    {
                        // Остаток не подходит (файл на сервере другой или .part испорчен): начинаем заново.
                        File.Delete(partPath);
                        if (allowRestart)
                        {
                            await DownloadCoreAsync(model, progress, ct, false);
                            return;
                        }
                        throw new IOException("Сервер не принял докачку. Повторите скачивание ещё раз.");
                    }

                    response.EnsureSuccessStatusCode();

                    bool resumed = response.StatusCode == HttpStatusCode.PartialContent;
                    if (!resumed) existing = 0;   // сервер отдал файл целиком

                    long remaining = response.Content.Headers.ContentLength ?? -1;
                    long total = remaining > 0 ? existing + remaining : 0;

                    using (Stream source = await response.Content.ReadAsStreamAsync(ct))
                    using (var target = new FileStream(partPath, resumed ? FileMode.Append : FileMode.Create,
                               FileAccess.Write, FileShare.None, 81920, true))
                    {
                        await CopyAsync(source, target, existing, total, progress, ct);
                    }

                    long finalLength = new FileInfo(partPath).Length;
                    if (total > 0 && finalLength != total)
                        throw new IOException("Файл скачан не полностью. Повторите: скачивание продолжится с того же места.");

                    if (finalLength < model.MinBytes)
                    {
                        File.Delete(partPath);
                        throw new IOException("Скачанный файл слишком мал и не похож на модель. Повторите скачивание.");
                    }

                    File.Move(partPath, finalPath, true);
                }
            }
        }

        /// <summary>Не начинаем скачивание, если на диске заведомо не хватит места.</summary>
        private static void EnsureFreeSpace(ModelInfo model, long alreadyDownloaded)
        {
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(AppPaths.ModelsDir));
                long need = (long)(model.ApproxMb * 1024L * 1024L * 1.05) - alreadyDownloaded;
                if (drive.AvailableFreeSpace < need)
                    throw new IOException("Недостаточно места на диске " + drive.Name + ": нужно около " +
                                          (need / 1048576) + " МБ свободно.");
            }
            catch (IOException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.Error(ex);   // не смогли узнать свободное место - не мешаем скачивать
            }
        }

        private static async Task CopyAsync(Stream source, Stream target, long alreadyDone, long total,
            Action<long, long> progress, CancellationToken ct)
        {
            byte[] chunk = new byte[81920];
            long done = alreadyDone;
            var clock = Stopwatch.StartNew();
            long lastReport = -1000;

            using (var stall = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                while (true)
                {
                    stall.CancelAfter(StallTimeout);   // каждый раз заново: ждём данные не дольше 30 секунд

                    int read;
                    try
                    {
                        read = await source.ReadAsync(chunk, 0, chunk.Length, stall.Token);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        throw new IOException("Нет данных от сервера 30 секунд. Проверьте интернет и повторите.");
                    }

                    if (read == 0) break;

                    await target.WriteAsync(chunk, 0, read, ct);
                    done += read;

                    if (progress != null && clock.ElapsedMilliseconds - lastReport >= 200)
                    {
                        lastReport = clock.ElapsedMilliseconds;
                        progress(done, total);
                    }
                }
            }

            await target.FlushAsync(ct);
            if (progress != null) progress(done, total);
        }
    }
}
