using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.ServiceModel;
using CrossEnvComponentComparer.Core.Model;
using Microsoft.Xrm.Sdk;

namespace CrossEnvComponentComparer.Core.Data
{
    public sealed class ClassifiedError
    {
        public ClassifiedError(ResultState state, string message, string guidance)
        {
            State = state;
            Message = message;
            Guidance = guidance;
        }

        public ResultState State { get; }

        public string Message { get; }

        public string Guidance { get; }
    }

    /// <summary>Maps exceptions to per-environment states with plain-language guidance.</summary>
    public static class ErrorClassifier
    {
        // Dataverse error codes (see "Web service error codes" in the Dataverse documentation).
        private const int PrivilegeDenied = unchecked((int)0x80040220);
        private const int ObjectDoesNotExist = unchecked((int)0x80040217);
        private const int EntityNotFound = unchecked((int)0x8004F500);
        private const int QueryBuilderNoEntity = unchecked((int)0x80041102);
        private const int QueryBuilderNoAttribute = unchecked((int)0x80041103);

        public static ClassifiedError Classify(Exception exception, string requiredTables = null)
        {
            var ex = Unwrap(exception);
            if (ex is FaultException<OrganizationServiceFault> fault)
            {
                var code = fault.Detail?.ErrorCode ?? 0;
                var message = fault.Detail?.Message ?? fault.Message;
                if (code == PrivilegeDenied || ContainsAny(message, "missing prv", "privilege", "does not have permission"))
                {
                    return NoAccess(message, requiredTables);
                }

                if (code == ObjectDoesNotExist || code == EntityNotFound || code == QueryBuilderNoEntity
                    || ContainsAny(message, "could not find entity", "does not exist", "entity with name"))
                {
                    return new ClassifiedError(ResultState.NotFound, message, NotFoundGuidance);
                }

                if (code == QueryBuilderNoAttribute)
                {
                    return new ClassifiedError(ResultState.Error, message,
                        "This environment does not have a column the tool expects (older platform version). Please report this on the tool's GitHub page.");
                }

                return new ClassifiedError(ResultState.Error, message, "Dataverse returned an error. See the message for details.");
            }

            if (ex is ReadOnlyViolationException)
            {
                return new ClassifiedError(ResultState.Error, ex.Message, "Internal safety check. Please report this on the tool's GitHub page.");
            }

            if (ex is TimeoutException || ex is CommunicationException || ex is WebException || ex is SocketException || ex is IOException
                || ContainsAny(ex.Message, "timed out", "timeout", "unable to connect", "remote name could not be resolved"))
            {
                return new ClassifiedError(ResultState.Unreachable, ex.Message, UnreachableGuidance);
            }

            if (ContainsAny(ex.Message, "401", "unauthorized", "token", "sign in"))
            {
                return new ClassifiedError(ResultState.SignInRequired, ex.Message, SignInGuidance);
            }

            return new ClassifiedError(ResultState.Error, ex.Message, "Unexpected error. The tool's log (XrmToolBox › Logs) has the details.");
        }

        public const string NotFoundGuidance =
            "The component was not found in this environment. Check the type, table and exact name, or use Search. " +
            "It may not have been deployed to this environment yet.";

        public const string UnreachableGuidance =
            "The environment could not be reached. Check the URL, your network or VPN, and that the environment is not disabled or in admin mode.";

        public const string SignInGuidance =
            "Your sign-in for this environment has expired or needs extra verification. Use 'Connect…' for this environment, then run again.";

        public static ClassifiedError NoAccess(string message, string requiredTables)
        {
            var tables = string.IsNullOrEmpty(requiredTables) ? "the customization tables" : requiredTables;
            return new ClassifiedError(ResultState.NoAccess, message,
                $"Your user in this environment cannot read {tables}. Ask an administrator for the System Customizer role (or read access to those tables).");
        }

        private static Exception Unwrap(Exception ex)
        {
            while ((ex is AggregateException || ex is System.Reflection.TargetInvocationException) && ex.InnerException != null)
            {
                ex = ex.InnerException;
            }

            return ex;
        }

        private static bool ContainsAny(string text, params string[] parts)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            foreach (var p in parts)
            {
                if (text.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
