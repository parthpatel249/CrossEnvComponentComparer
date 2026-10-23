using System;
using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Threading;
using CrossEnvComponentComparer.Core.Data;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Tooling.Connector;

namespace CrossEnvComponentComparer.Connections
{
    public enum ConnectState
    {
        Connected,
        SignInRequired,
        Failed,
    }

    public sealed class ConnectOutcome
    {
        public ConnectOutcome(ConnectState state, IOrganizationService service, string error)
        {
            State = state;
            Service = service;
            Error = error;
        }

        public ConnectState State { get; }

        /// <summary>Read-only service; null unless <see cref="State"/> is Connected.</summary>
        public IOrganizationService Service { get; }

        public string Error { get; }
    }

    /// <summary>
    /// Connects saved connections in the background and caches the read-only services for the session.
    /// Connections are opened on STA threads so that XrmToolBox can show a sign-in prompt when a token has expired.
    /// </summary>
    public sealed class ConnectionPool
    {
        private readonly ConcurrentDictionary<Guid, IOrganizationService> services = new ConcurrentDictionary<Guid, IOrganizationService>();

        public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(90);

        public void Forget(Guid connectionId)
        {
            services.TryRemove(connectionId, out _);
        }

        /// <summary>Registers a service that XrmToolBox already connected (main or additional connection).</summary>
        public void Register(Guid connectionId, IOrganizationService service)
        {
            if (service != null)
            {
                services[connectionId] = service as ReadOnlyOrganizationService ?? new ReadOnlyOrganizationService(service);
            }
        }

        public ConnectOutcome Connect(SavedConnection connection)
        {
            if (services.TryGetValue(connection.Id, out var cached))
            {
                return new ConnectOutcome(ConnectState.Connected, cached, null);
            }

            try
            {
                var client = RunOnSta(() =>
                {
                    var existing = connection.Detail.ServiceClient;
                    return existing != null && existing.IsReady ? existing : connection.Detail.GetCrmServiceClient(false);
                }, ConnectTimeout);

                if (client == null || !client.IsReady)
                {
                    var error = client?.LastCrmError;
                    if (string.IsNullOrWhiteSpace(error))
                    {
                        error = client?.LastCrmException?.Message ?? "The connection could not be opened.";
                    }

                    return new ConnectOutcome(Classify(error), null, error);
                }

                var service = new ReadOnlyOrganizationService(client);
                services[connection.Id] = service;
                return new ConnectOutcome(ConnectState.Connected, service, null);
            }
            catch (TimeoutException)
            {
                return new ConnectOutcome(ConnectState.Failed, null,
                    $"Timed out after {ConnectTimeout.TotalSeconds:0} seconds while connecting.");
            }
            catch (Exception ex)
            {
                return new ConnectOutcome(Classify(ex.ToString()), null, ex.GetBaseException().Message);
            }
        }

        internal static ConnectState Classify(string error)
        {
            if (string.IsNullOrEmpty(error))
            {
                return ConnectState.Failed;
            }

            var e = error.ToLowerInvariant();
            string[] signInMarkers =
            {
                "interaction", "interactive", "aadsts50076", "aadsts50079", "aadsts50158", "aadsts65001",
                "aadsts700082", "aadsts70043", "mfa", "multi-factor", "sign in", "sign-in", "user_canceled",
                "refresh token", "password", "credentials",
            };

            foreach (var marker in signInMarkers)
            {
                if (e.Contains(marker))
                {
                    return ConnectState.SignInRequired;
                }
            }

            return ConnectState.Failed;
        }

        private static T RunOnSta<T>(Func<T> func, TimeSpan timeout)
        {
            var result = default(T);
            ExceptionDispatchInfo error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    result = func();
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
            })
            {
                IsBackground = true,
                Name = "CECC connect",
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            if (!thread.Join(timeout))
            {
                throw new TimeoutException();
            }

            error?.Throw();
            return result;
        }
    }
}
