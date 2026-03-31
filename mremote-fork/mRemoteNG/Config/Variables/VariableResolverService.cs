using System.Security;
using mRemoteNG.Security; // ConvertToUnsecureString

namespace mRemoteNG.Config.Variables
{
    /// <summary>
    /// Resolve tokens no formato {NOME_DA_VARIAVEL} usando os dados em memória
    /// do <see cref="VariablesManager"/>.
    ///
    /// Regras:
    ///  - Se a string NÃO começar com "{" ela é retornada sem modificação (fallback nativo).
    ///  - Se o token existir no repositório, o valor correspondente é retornado.
    ///  - Se o token NÃO existir, a string original é retornada (fallback obrigatório do spec).
    /// </summary>
    public static class VariableResolverService
    {
        /// <summary>Resolve um campo de texto simples (ex: Username, Domain, Hostname).</summary>
        public static string Resolve(string value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith("{"))
                return value;

            string token = value.Trim();

            // Tenta Credential
            CredentialVariable cred = VariablesManager.Instance.FindCredential(token);
            if (cred != null)
                return cred.Username;

            // Tenta Gateway hostname
            GatewayVariable gw = VariablesManager.Instance.FindGateway(token);
            if (gw != null)
                return gw.RDGatewayHostname;

            // Fallback: retorna o valor original sem quebrar
            return value;
        }

        /// <summary>Resolve o campo Username de um token de Credential.</summary>
        public static string ResolveUsername(string value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith("{"))
                return value;

            CredentialVariable cred = VariablesManager.Instance.FindCredential(value.Trim());
            return cred != null ? cred.Username : value;
        }

        /// <summary>Resolve o campo Domain de um token de Credential.</summary>
        public static string ResolveDomain(string value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith("{"))
                return value;

            CredentialVariable cred = VariablesManager.Instance.FindCredential(value.Trim());
            return cred != null ? cred.Domain : value;
        }

        /// <summary>
        /// Resolve a Password de um token de Credential, retornando como SecureString.
        /// Se não houver match, retorna null (o caller mantém a senha original).
        /// </summary>
        public static SecureString ResolvePassword(string value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith("{"))
                return null;

            CredentialVariable cred = VariablesManager.Instance.FindCredential(value.Trim());
            return cred?.Password;
        }

        /// <summary>Resolve o RDGatewayHostname de um token de Gateway.</summary>
        public static string ResolveGatewayHostname(string value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith("{"))
                return value;

            GatewayVariable gw = VariablesManager.Instance.FindGateway(value.Trim());
            return gw != null ? gw.RDGatewayHostname : value;
        }

        /// <summary>Resolve o SSHTunnelConnectionName de um token de Gateway.</summary>
        public static string ResolveGatewaySSHTunnel(string value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith("{"))
                return value;

            GatewayVariable gw = VariablesManager.Instance.FindGateway(value.Trim());
            return gw != null ? gw.SSHTunnelConnectionName : value;
        }
    }
}
