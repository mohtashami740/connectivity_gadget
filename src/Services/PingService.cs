using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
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
                string host = target.Host;
                int timeoutMs = target.TimeoutMs;
                int generation = target.Generation;
                bool success = mode == "url"
                    ? await CheckUrlAsync(target, host, timeoutMs, generation)
                    : await CheckPingAsync(target, host, timeoutMs, generation);

                // Address or mode changed while the check was running: the
                // result belongs to the old definition, so discard it.
                if (target.Generation != generation) return;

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

        /// <summary>
        /// ICMP check whose total duration — host-name lookup PLUS ping — is
        /// limited by the target's timeout. Ping.SendPingAsync(hostName, …)
        /// applies the timeout only to the echo itself; resolving a
        /// non-existent name can take several seconds on a domain network
        /// (DNS suffixes, LLMNR/NetBIOS fallback), which used to stall the
        /// target far beyond its timeout. So the name is resolved here with
        /// its own deadline, and the ping gets whatever time is left.
        /// </summary>
        private static async Task<bool> CheckPingAsync(PingTargetViewModel target, string host, int timeoutMs, int generation)
        {
            PingReply? reply = null;
            try
            {
                var clock = Stopwatch.StartNew();
                IPAddress? address = await ResolveAsync(host, timeoutMs);
                int remainingMs = timeoutMs - (int)clock.ElapsedMilliseconds;
                if (address != null && remainingMs > 0)
                {
                    using var ping = new Ping();
                    reply = await ping.SendPingAsync(address, remainingMs);
                }
            }
            catch
            {
                reply = null; // lookup failure/timeout or ping error
            }

            if (target.Generation == generation)
                target.UpdateStatus(reply);
            return reply != null && reply.Status == IPStatus.Success;
        }

        /// <summary>
        /// Returns the address to ping: the host itself if it is an IP literal,
        /// otherwise the first IPv4 (else first) address of the name. Returns
        /// null if the name does not resolve; throws TimeoutException if the
        /// lookup does not finish within <paramref name="timeoutMs"/>.
        /// </summary>
        private static async Task<IPAddress?> ResolveAsync(string host, int timeoutMs)
        {
            if (IPAddress.TryParse(host, out IPAddress? literal))
                return literal;

            using var cts = new CancellationTokenSource(timeoutMs);
            Task<IPAddress[]> lookup = Dns.GetHostAddressesAsync(host, cts.Token);
            // If the OS lookup ignores cancellation, stop waiting anyway and
            // observe its eventual failure so it is never reported as an
            // unobserved task exception.
            _ = lookup.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            IPAddress[] addresses = await lookup.WaitAsync(TimeSpan.FromMilliseconds(timeoutMs));

            return addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)
                   ?? addresses.FirstOrDefault();
        }

        private static async Task<bool> CheckUrlAsync(PingTargetViewModel target, string host, int timeoutMs, int generation)
        {
            int statusCode = 0;
            long elapsedMs = 0;
            bool gotResponse = false;

            try
            {
                using var cts = new CancellationTokenSource(timeoutMs);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                using var response = await Http.GetAsync(
                    host, HttpCompletionOption.ResponseHeadersRead, cts.Token);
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

            if (target.Generation == generation)
                target.UpdateFromHttpResponse(gotResponse, statusCode, elapsedMs);
            return gotResponse && statusCode > 0 && statusCode < 500;
        }
    }
}
