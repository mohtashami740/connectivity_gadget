using System;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ConnectivityGadget.Models;

namespace ConnectivityGadget.Services
{
    public class PingService
    {
        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = true,
                UseCookies = false,
            };
            // Per-request timeouts come from each target (CancellationToken),
            // so the client itself never times out.
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"ConnectivityGadget/{version}");
            return client;
        }

        /// <summary>Runs one check for the target (ICMP ping or HTTP GET depending
        /// on its mode), then updates the rolling connection percentage using the
        /// target's own window size.</summary>
        public async Task CheckAsync(PingTargetViewModel target)
        {
            // Only one check per target at a time. Without this guard the 250 ms
            // scheduler loop would start a new check on every tick while a slow
            // check (e.g. a 5 s URL timeout) is still pending.
            if (target.IsChecking) return;
            target.IsChecking = true;

            // Schedule the next check BEFORE awaiting, measured from the start
            // of this check. If a check takes longer than the interval, the next
            // one starts as soon as this one finishes.
            DateTime startUtc = DateTime.UtcNow;
            target.CycleStartUtc = startUtc;
            target.NextCheckUtc = startUtc.AddSeconds(Math.Max(1, target.IntervalSeconds));

            try
            {
                string mode = target.Mode;
                int timeoutMs = target.TimeoutMs;
                bool success = mode == "url"
                    ? await CheckUrlAsync(target, timeoutMs)
                    : await CheckPingAsync(target, timeoutMs);

                // Mode changed while the check was running: the result belongs
                // to the old mode, so discard it.
                if (target.Mode != mode) return;

                var queue = target.Samples;
                queue.Enqueue(success);
                while (queue.Count > Math.Max(2, target.WindowSize))
                {
                    queue.Dequeue();
                }

                int successCount = queue.Count(q => q);
                int connectionPercent = queue.Count > 0 ? (successCount * 100 / queue.Count) : 0;
                target.UpdateConnection(connectionPercent);
            }
            finally
            {
                target.IsChecking = false;
            }
        }

        private static async Task<bool> CheckPingAsync(PingTargetViewModel target, int timeoutMs)
        {
            PingReply? reply;
            try
            {
                using var ping = new Ping();
                reply = await ping.SendPingAsync(target.Host, timeoutMs);
            }
            catch
            {
                reply = null;
            }

            target.UpdateStatus(reply);
            return reply != null && reply.Status == IPStatus.Success;
        }

        private static async Task<bool> CheckUrlAsync(PingTargetViewModel target, int timeoutMs)
        {
            int statusCode = 0;
            long elapsedMs = 0;
            bool gotResponse = false;

            try
            {
                using var cts = new CancellationTokenSource(timeoutMs);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                using var response = await Http.GetAsync(
                    target.Host, HttpCompletionOption.ResponseHeadersRead, cts.Token);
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
    }
}
