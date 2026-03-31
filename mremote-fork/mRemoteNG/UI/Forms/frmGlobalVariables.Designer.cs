namespace mRemoteNG.UI.Forms
{
    partial class frmGlobalVariables
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
                components.Dispose();
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            tabControl = new System.Windows.Forms.TabControl();
            tabCredentials = new System.Windows.Forms.TabPage();
            dgvCredentials = new System.Windows.Forms.DataGridView();
            colCredVarName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            colCredUsername = new System.Windows.Forms.DataGridViewTextBoxColumn();
            colCredPassword = new System.Windows.Forms.DataGridViewTextBoxColumn();
            colCredDomain = new System.Windows.Forms.DataGridViewTextBoxColumn();
            tabGateways = new System.Windows.Forms.TabPage();
            dgvGateways = new System.Windows.Forms.DataGridView();
            colGwVarName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            colGwHostname = new System.Windows.Forms.DataGridViewTextBoxColumn();
            colGwSSHTunnel = new System.Windows.Forms.DataGridViewTextBoxColumn();
            pnlButtons = new System.Windows.Forms.Panel();
            btnOk = new System.Windows.Forms.Button();
            btnCancel = new System.Windows.Forms.Button();

            tabControl.SuspendLayout();
            tabCredentials.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)dgvCredentials).BeginInit();
            tabGateways.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)dgvGateways).BeginInit();
            pnlButtons.SuspendLayout();
            SuspendLayout();

            // -----------------------------------------------------------------------
            // tabControl
            // -----------------------------------------------------------------------
            tabControl.Controls.Add(tabCredentials);
            tabControl.Controls.Add(tabGateways);
            tabControl.Dock = System.Windows.Forms.DockStyle.Fill;
            tabControl.Location = new System.Drawing.Point(0, 0);
            tabControl.Name = "tabControl";
            tabControl.SelectedIndex = 0;
            tabControl.Size = new System.Drawing.Size(700, 420);
            tabControl.TabIndex = 0;

            // -----------------------------------------------------------------------
            // tabCredentials
            // -----------------------------------------------------------------------
            tabCredentials.Controls.Add(dgvCredentials);
            tabCredentials.Location = new System.Drawing.Point(4, 24);
            tabCredentials.Name = "tabCredentials";
            tabCredentials.Padding = new System.Windows.Forms.Padding(3);
            tabCredentials.Size = new System.Drawing.Size(692, 392);
            tabCredentials.TabIndex = 0;
            tabCredentials.Text = "Credentials";
            tabCredentials.UseVisualStyleBackColor = true;

            // -----------------------------------------------------------------------
            // dgvCredentials
            // -----------------------------------------------------------------------
            dgvCredentials.AllowUserToAddRows = true;
            dgvCredentials.AllowUserToDeleteRows = true;
            dgvCredentials.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            dgvCredentials.Columns.AddRange(colCredVarName, colCredUsername, colCredPassword, colCredDomain);
            dgvCredentials.Dock = System.Windows.Forms.DockStyle.Fill;
            dgvCredentials.Location = new System.Drawing.Point(3, 3);
            dgvCredentials.Name = "dgvCredentials";
            dgvCredentials.Size = new System.Drawing.Size(686, 386);
            dgvCredentials.TabIndex = 0;

            colCredVarName.HeaderText = "Variable Name";
            colCredVarName.Name = "colCredVarName";
            colCredVarName.Width = 160;

            colCredUsername.HeaderText = "Username";
            colCredUsername.Name = "colCredUsername";
            colCredUsername.Width = 160;

            colCredPassword.HeaderText = "Password";
            colCredPassword.Name = "colCredPassword";
            colCredPassword.Width = 160;

            colCredDomain.HeaderText = "Domain";
            colCredDomain.Name = "colCredDomain";
            colCredDomain.Width = 160;

            // -----------------------------------------------------------------------
            // tabGateways
            // -----------------------------------------------------------------------
            tabGateways.Controls.Add(dgvGateways);
            tabGateways.Location = new System.Drawing.Point(4, 24);
            tabGateways.Name = "tabGateways";
            tabGateways.Padding = new System.Windows.Forms.Padding(3);
            tabGateways.Size = new System.Drawing.Size(692, 392);
            tabGateways.TabIndex = 1;
            tabGateways.Text = "Gateways";
            tabGateways.UseVisualStyleBackColor = true;

            // -----------------------------------------------------------------------
            // dgvGateways
            // -----------------------------------------------------------------------
            dgvGateways.AllowUserToAddRows = true;
            dgvGateways.AllowUserToDeleteRows = true;
            dgvGateways.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            dgvGateways.Columns.AddRange(colGwVarName, colGwHostname, colGwSSHTunnel);
            dgvGateways.Dock = System.Windows.Forms.DockStyle.Fill;
            dgvGateways.Location = new System.Drawing.Point(3, 3);
            dgvGateways.Name = "dgvGateways";
            dgvGateways.Size = new System.Drawing.Size(686, 386);
            dgvGateways.TabIndex = 0;

            colGwVarName.HeaderText = "Variable Name";
            colGwVarName.Name = "colGwVarName";
            colGwVarName.Width = 200;

            colGwHostname.HeaderText = "RD Gateway Hostname";
            colGwHostname.Name = "colGwHostname";
            colGwHostname.Width = 240;

            colGwSSHTunnel.HeaderText = "SSH Tunnel Connection";
            colGwSSHTunnel.Name = "colGwSSHTunnel";
            colGwSSHTunnel.Width = 220;

            // -----------------------------------------------------------------------
            // pnlButtons
            // -----------------------------------------------------------------------
            pnlButtons.Controls.Add(btnOk);
            pnlButtons.Controls.Add(btnCancel);
            pnlButtons.Dock = System.Windows.Forms.DockStyle.Bottom;
            pnlButtons.Height = 40;
            pnlButtons.Name = "pnlButtons";

            btnOk.Anchor = System.Windows.Forms.AnchorStyles.Right;
            btnOk.Location = new System.Drawing.Point(524, 8);
            btnOk.Name = "btnOk";
            btnOk.Size = new System.Drawing.Size(75, 23);
            btnOk.TabIndex = 0;
            btnOk.Text = "OK";
            btnOk.Click += btnOk_Click;

            btnCancel.Anchor = System.Windows.Forms.AnchorStyles.Right;
            btnCancel.Location = new System.Drawing.Point(608, 8);
            btnCancel.Name = "btnCancel";
            btnCancel.Size = new System.Drawing.Size(75, 23);
            btnCancel.TabIndex = 1;
            btnCancel.Text = "Cancel";
            btnCancel.Click += btnCancel_Click;

            // -----------------------------------------------------------------------
            // frmGlobalVariables
            // -----------------------------------------------------------------------
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(700, 460);
            Controls.Add(tabControl);
            Controls.Add(pnlButtons);
            MinimumSize = new System.Drawing.Size(716, 499);
            Name = "frmGlobalVariables";
            StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            Text = "Global Variables Manager";
            Load += frmGlobalVariables_Load;

            tabControl.ResumeLayout(false);
            tabCredentials.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)dgvCredentials).EndInit();
            tabGateways.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)dgvGateways).EndInit();
            pnlButtons.ResumeLayout(false);
            ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.TabControl tabControl;
        private System.Windows.Forms.TabPage tabCredentials;
        private System.Windows.Forms.DataGridView dgvCredentials;
        private System.Windows.Forms.DataGridViewTextBoxColumn colCredVarName;
        private System.Windows.Forms.DataGridViewTextBoxColumn colCredUsername;
        private System.Windows.Forms.DataGridViewTextBoxColumn colCredPassword;
        private System.Windows.Forms.DataGridViewTextBoxColumn colCredDomain;
        private System.Windows.Forms.TabPage tabGateways;
        private System.Windows.Forms.DataGridView dgvGateways;
        private System.Windows.Forms.DataGridViewTextBoxColumn colGwVarName;
        private System.Windows.Forms.DataGridViewTextBoxColumn colGwHostname;
        private System.Windows.Forms.DataGridViewTextBoxColumn colGwSSHTunnel;
        private System.Windows.Forms.Panel pnlButtons;
        private System.Windows.Forms.Button btnOk;
        private System.Windows.Forms.Button btnCancel;
    }
}
