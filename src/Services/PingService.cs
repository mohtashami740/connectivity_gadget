using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using ConnectivityGadget.Models;

namespace ConnectivityGadget.Services
{
    public class PingService
    {
        private const int TimeoutMs = 1000;
        private readonly Dictionary<string, Queue<bool>> _history = new();
        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = true,
                UseCookies = false,
            };
            var client = new HttpClient(handler);
            client.Timeout = TimeSpan.FromMilliseconds(5000);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ConnectivityGadget/1.4");
            return client;
        }

        /// <summary>Runs one check for the target (ICMP ping or HTTP GET depending
        /// on its mode), then updates the rolling connection percentage using the
        /// target's own window size.</summary>
        public async Task CheckAsync(PingTargetViewModel target)
        {
            if (!_history.ContainsKey(target.Host))
            {
                _history[target.Host] = new Queue<bool>();
            }

            var queue = _history[target.Host];
            bool success = target.Mode == "url"
                ? await CheckUrlAsync(target)
                : await CheckPingAsync(target);

            target.NextCheckUtc = DateTime.UtcNow.AddSeconds(Math.Max(1, target.IntervalSeconds));

            queue.Enqueue(success);
            while (queue.Count > Math.Max(2, target.WindowSize))
            {
                queue.Dequeue();
            }

            int successCount = queue.Count(q => q);
            int connectionPercent = queue.Count > 0 ? (successCount * 100 / queue.Count) : 0;
            target.UpdateConnection(connectionPercent);
        }

        private static async Task<bool> CheckPingAsync(PingTargetViewModel target)
        {
            PingReply? reply;
            try
            {
                using var ping = new Ping();
                reply = await ping.SendPingAsync(target.Host, TimeoutMs);
            }
            catch
            {
                reply = null;
            }

            target.UpdateStatus(reply);
            return reply != null && reply.Status == IPStatus.Success;
        }

        private static async Task<bool> CheckUrlAsync(PingTargetViewModel target)
        {
            int statusCode = 0;
            long elapsedMs = 0;
            bool gotResponse = false;

            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                using var response = await Http.GetAsync(
                    target.Host, HttpCompletionOption.ResponseHeadersRead);
                sw.Stop();
                gotResponse = true;
                statusCode = (int)response.StatusCode;
                elapsedMs = sw.ElapsedMilliseconds;
            }
            catch (TaskCanceledException)
            {
                // timeout
            }
            catch (HttpRequestException)
            {
                // DNS failure / connection refused / TLS error
            }
            catch
            {
                // any other transport error counts as unreachable
            }

            target.UpdateFromHttpResponse(gotResponse, statusCode, elapsedMs);
            return gotResponse && statusCode > 0 && statusCode < 500;
        }

        /// <summary>Drops stored history when a target is removed.</summary>
        public void Forget(string host)
        {
            _history.Remove(host);
        }
    }
}
