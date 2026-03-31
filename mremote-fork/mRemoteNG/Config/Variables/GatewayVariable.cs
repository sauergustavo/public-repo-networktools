namespace mRemoteNG.Config.Variables
{
    public class GatewayVariable
    {
        /// <summary>
        /// Nome da variável usada na sintaxe {NOME}
        /// </summary>
        public string VariableName { get; set; } = string.Empty;

        public string RDGatewayHostname { get; set; } = string.Empty;

        /// <summary>
        /// Nome da conexão SSH a ser usada como tunnel (opcional).
        /// </summary>
        public string SSHTunnelConnectionName { get; set; } = string.Empty;
    }
}
