using System.Security;

namespace mRemoteNG.Config.Variables
{
    public class CredentialVariable
    {
        /// <summary>
        /// Nome da variável usada na sintaxe {NOME}
        /// </summary>
        public string VariableName { get; set; } = string.Empty;

        public string Username { get; set; } = string.Empty;

        /// <summary>
        /// Senha em memória como SecureString; serializada criptografada em disco.
        /// </summary>
        public SecureString Password { get; set; } = new SecureString();

        public string Domain { get; set; } = string.Empty;
    }
}
