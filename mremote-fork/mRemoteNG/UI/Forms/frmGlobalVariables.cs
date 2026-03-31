using System;
using System.Runtime.Versioning;
using System.Security;
using System.Windows.Forms;
using mRemoteNG.Config.Variables;
using mRemoteNG.Security;

namespace mRemoteNG.UI.Forms
{
    /// <summary>
    /// Gerenciador de Variáveis Globais.
    /// Aba 1 — Credentials: VariableName, Username, Password, Domain
    /// Aba 2 — Gateways:    VariableName, RDGatewayHostname, SSHTunnelConnectionName
    /// </summary>
    [SupportedOSPlatform("windows")]
    public partial class frmGlobalVariables : Form
    {
        public frmGlobalVariables()
        {
            InitializeComponent();
        }

        // =========================================================================
        // Load
        // =========================================================================
        private void frmGlobalVariables_Load(object sender, EventArgs e)
        {
            LoadCredentialsGrid();
            LoadGatewaysGrid();
        }

        private void LoadCredentialsGrid()
        {
            dgvCredentials.Rows.Clear();
            foreach (CredentialVariable cred in VariablesManager.Instance.Credentials)
            {
                dgvCredentials.Rows.Add(
                    cred.VariableName,
                    cred.Username,
                    cred.Password?.ConvertToUnsecureString() ?? string.Empty,
                    cred.Domain);
            }
        }

        private void LoadGatewaysGrid()
        {
            dgvGateways.Rows.Clear();
            foreach (GatewayVariable gw in VariablesManager.Instance.Gateways)
            {
                dgvGateways.Rows.Add(
                    gw.VariableName,
                    gw.RDGatewayHostname,
                    gw.SSHTunnelConnectionName);
            }
        }

        // =========================================================================
        // Save (OK)
        // =========================================================================
        private void btnOk_Click(object sender, EventArgs e)
        {
            ApplyCredentialsFromGrid();
            ApplyGatewaysFromGrid();

            VariablesManager.Instance.SaveCredentials();
            VariablesManager.Instance.SaveGateways();

            DialogResult = DialogResult.OK;
            Close();
        }

        private void ApplyCredentialsFromGrid()
        {
            VariablesManager.Instance.Credentials.Clear();
            foreach (DataGridViewRow row in dgvCredentials.Rows)
            {
                if (row.IsNewRow) continue;
                string varName = row.Cells[0].Value?.ToString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(varName)) continue;

                string plainPwd = row.Cells[2].Value?.ToString() ?? string.Empty;
                SecureString ss = new SecureString();
                foreach (char c in plainPwd) ss.AppendChar(c);
                ss.MakeReadOnly();

                VariablesManager.Instance.Credentials.Add(new CredentialVariable
                {
                    VariableName = varName,
                    Username     = row.Cells[1].Value?.ToString() ?? string.Empty,
                    Password     = ss,
                    Domain       = row.Cells[3].Value?.ToString() ?? string.Empty,
                });
            }
        }

        private void ApplyGatewaysFromGrid()
        {
            VariablesManager.Instance.Gateways.Clear();
            foreach (DataGridViewRow row in dgvGateways.Rows)
            {
                if (row.IsNewRow) continue;
                string varName = row.Cells[0].Value?.ToString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(varName)) continue;

                VariablesManager.Instance.Gateways.Add(new GatewayVariable
                {
                    VariableName            = varName,
                    RDGatewayHostname       = row.Cells[1].Value?.ToString() ?? string.Empty,
                    SSHTunnelConnectionName = row.Cells[2].Value?.ToString() ?? string.Empty,
                });
            }
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}
