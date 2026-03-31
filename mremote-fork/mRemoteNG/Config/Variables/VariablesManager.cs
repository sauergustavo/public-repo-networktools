using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Versioning;
using System.Security;
using System.Xml.Linq;
using mRemoteNG.App;
using mRemoteNG.Messages;
using mRemoteNG.Security; // inclui SecureStringExtensions
using mRemoteNG.Security.SymmetricEncryption;

namespace mRemoteNG.Config.Variables
{
    /// <summary>
    /// Serviço singleton que mantém em memória e persiste em disco as listas de
    /// CredentialVariable e GatewayVariable.
    ///
    /// Arquivos:
    ///   %APPDATA%\mRemoteNG\mRemoteNG_credentials.xml  (senhas criptografadas via AES-GCM)
    ///   %APPDATA%\mRemoteNG\mRemoteNG_gateways.xml      (texto puro)
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class VariablesManager
    {
        // -------------------------------------------------------------------------
        // Singleton
        // -------------------------------------------------------------------------
        private static readonly Lazy<VariablesManager> _instance = new(() => new VariablesManager());
        public static VariablesManager Instance => _instance.Value;

        // -------------------------------------------------------------------------
        // Paths
        // -------------------------------------------------------------------------
        private static string AppDataDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "mRemoteNG");

        public static string CredentialsFilePath =>
            Path.Combine(AppDataDir, "mRemoteNG_credentials.xml");

        public static string GatewaysFilePath =>
            Path.Combine(AppDataDir, "mRemoteNG_gateways.xml");

        // -------------------------------------------------------------------------
        // In-memory lists
        // -------------------------------------------------------------------------
        public List<CredentialVariable> Credentials { get; } = new List<CredentialVariable>();
        public List<GatewayVariable> Gateways { get; } = new List<GatewayVariable>();

        // -------------------------------------------------------------------------
        // Crypto helper
        // -------------------------------------------------------------------------
        private readonly AeadCryptographyProvider _crypto = new AeadCryptographyProvider();

        private SecureString EncryptionKey => Runtime.EncryptionKey;

        // -------------------------------------------------------------------------
        // Initialise (called on app boot)
        // -------------------------------------------------------------------------
        public void Initialize()
        {
            Directory.CreateDirectory(AppDataDir);
            LoadCredentials();
            LoadGateways();
        }

        // =========================================================================
        // CREDENTIALS
        // =========================================================================

        public void LoadCredentials()
        {
            Credentials.Clear();
            if (!File.Exists(CredentialsFilePath))
            {
                SaveCredentials(); // cria arquivo vazio
                return;
            }

            try
            {
                XDocument doc = XDocument.Load(CredentialsFilePath);
                foreach (XElement el in doc.Root?.Elements("Credential") ?? [])
                {
                    string encPwd = el.Attribute("Password")?.Value ?? string.Empty;
                    string plainPwd = string.IsNullOrEmpty(encPwd)
                        ? string.Empty
                        : _crypto.Decrypt(encPwd, EncryptionKey);

                    SecureString ss = new SecureString();
                    foreach (char c in plainPwd) ss.AppendChar(c);
                    ss.MakeReadOnly();

                    Credentials.Add(new CredentialVariable
                    {
                        VariableName = el.Attribute("VariableName")?.Value ?? string.Empty,
                        Username     = el.Attribute("Username")?.Value ?? string.Empty,
                        Password     = ss,
                        Domain       = el.Attribute("Domain")?.Value ?? string.Empty,
                    });
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(
                    "VariablesManager: Falha ao carregar mRemoteNG_credentials.xml", ex, MessageClass.WarningMsg);
            }
        }

        public void SaveCredentials()
        {
            try
            {
                XDocument doc = new XDocument(
                    new XDeclaration("1.0", "utf-8", null),
                    new XElement("Credentials"));

                foreach (CredentialVariable cred in Credentials)
                {
                    string plainPwd  = cred.Password?.ConvertToUnsecureString() ?? string.Empty;
                    string encPwd    = string.IsNullOrEmpty(plainPwd)
                        ? string.Empty
                        : _crypto.Encrypt(plainPwd, EncryptionKey);

                    doc.Root!.Add(new XElement("Credential",
                        new XAttribute("VariableName", cred.VariableName),
                        new XAttribute("Username",     cred.Username),
                        new XAttribute("Password",     encPwd),
                        new XAttribute("Domain",       cred.Domain)));
                }

                doc.Save(CredentialsFilePath);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(
                    "VariablesManager: Falha ao salvar mRemoteNG_credentials.xml", ex, MessageClass.WarningMsg);
            }
        }

        // =========================================================================
        // GATEWAYS  (texto puro, conforme especificação)
        // =========================================================================

        public void LoadGateways()
        {
            Gateways.Clear();
            if (!File.Exists(GatewaysFilePath))
            {
                SaveGateways(); // cria arquivo vazio
                return;
            }

            try
            {
                XDocument doc = XDocument.Load(GatewaysFilePath);
                foreach (XElement el in doc.Root?.Elements("Gateway") ?? [])
                {
                    Gateways.Add(new GatewayVariable
                    {
                        VariableName          = el.Attribute("VariableName")?.Value ?? string.Empty,
                        RDGatewayHostname     = el.Attribute("RDGatewayHostname")?.Value ?? string.Empty,
                        SSHTunnelConnectionName = el.Attribute("SSHTunnelConnectionName")?.Value ?? string.Empty,
                    });
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(
                    "VariablesManager: Falha ao carregar mRemoteNG_gateways.xml", ex, MessageClass.WarningMsg);
            }
        }

        public void SaveGateways()
        {
            try
            {
                XDocument doc = new XDocument(
                    new XDeclaration("1.0", "utf-8", null),
                    new XElement("Gateways"));

                foreach (GatewayVariable gw in Gateways)
                {
                    doc.Root!.Add(new XElement("Gateway",
                        new XAttribute("VariableName",            gw.VariableName),
                        new XAttribute("RDGatewayHostname",       gw.RDGatewayHostname),
                        new XAttribute("SSHTunnelConnectionName", gw.SSHTunnelConnectionName)));
                }

                doc.Save(GatewaysFilePath);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(
                    "VariablesManager: Falha ao salvar mRemoteNG_gateways.xml", ex, MessageClass.WarningMsg);
            }
        }

        // =========================================================================
        // Lookup helpers  (usados pelo VariableResolverService)
        // =========================================================================

        public CredentialVariable FindCredential(string variableName) =>
            Credentials.Find(c => c.VariableName.Equals(variableName, StringComparison.OrdinalIgnoreCase));

        public GatewayVariable FindGateway(string variableName) =>
            Gateways.Find(g => g.VariableName.Equals(variableName, StringComparison.OrdinalIgnoreCase));
    }
}
