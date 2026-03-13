using System;
using System.Windows;
using System.Windows.Controls;
using SIGO.Data;
using SIGO.Data.Repositories;
using SIGO.UI.Helpers;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    public partial class OperationalSettingsPage : Page
    {
        private readonly OperationalSettingsRepository _repository;
        private readonly AppConfigService _appConfigService;
        private UnitsPreferences? _unitsPreferences;

        public OperationalSettingsPage()
        {
            InitializeComponent();

            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null) throw new InvalidOperationException("DatabaseManager não inicializado");

            _repository = new OperationalSettingsRepository(dbManager);
            _appConfigService = new AppConfigService(dbManager);

            LoadSettings();
        }

        private void LoadSettings()
        {
            try
            {
                // Carregar preferências de unidades
                _unitsPreferences = UnitsPreferences.Load();
                
                // Configurar seleção inicial dos combos de unidades (se existirem no XAML)
                if (this.FindName("EnergyUnitCombo") is ComboBox energyCombo)
                {
                    energyCombo.SelectedIndex = _unitsPreferences.EnergyUnitPreference == UnitsPreferences.EnergyUnit.MW ? 0 : 1;
                }
                if (this.FindName("FuelUnitCombo") is ComboBox fuelCombo)
                {
                    fuelCombo.SelectedIndex = _unitsPreferences.FuelUnitPreference == UnitsPreferences.FuelConsumptionUnit.kgMW ? 0 : 1;
                }

                // Óleo Lubrificante
                NivelMaxCarterTextBox.Text = _repository.GetNivelMaxCarterCm().ToString("F2");
                NivelMinCarterTextBox.Text = _repository.GetNivelMinCarterCm().ToString("F2");
                FatorCmLitrosTextBox.Text = _repository.GetFatorCmParaLitrosLO().ToString("F2");

                // Parâmetros de Projeto (Globais)
                PotenciaGlobalTextBox.Text = _repository.GetPotenciaNominalGlobal().ToString("F2");
                ConsumoIdealGlobalTextBox.Text = _repository.GetConsumoIdealGlobal().ToString("F2");

                // Combustível (LFO = Diesel)
                DensidadeLFOTextBox.Text = _repository.GetDensidadeLFOKgDm3().ToString("F3");
                DensidadeHFOTextBox.Text = _repository.GetDensidadeHFOKgDm3().ToString("F3");
                DensidadeLubrificanteTextBox.Text = _repository.GetDensidadeLubrificanteKgDm3().ToString("F3");
                DensidadeBorraTextBox.Text = _repository.GetDensidadeBorraKgDm3().ToString("F3");

                // Tanques HFO
                LastroHFOTanque1TextBox.Text = _repository.GetLastroHFOTanque1M3().ToString("F2");
                LastroHFOTanque2TextBox.Text = _repository.GetLastroHFOTanque2M3().ToString("F2");
                LastroHFOTanqueInterTextBox.Text = _repository.GetLastroHFOTanqueInterM3().ToString("F2");
                LastroHFOTanqueDiarioTextBox.Text = _repository.GetLastroHFOTanqueDiarioM3().ToString("F2");
                
                // Tanque LFO
                LastroLFOTextBox.Text = _repository.GetLastroTanqueLFOM3().ToString("F2");

                // SFOC (Specific Fuel Oil Consumption)
                SfocLimitPadraoTextBox.Text = _repository.GetSfocLimitPadrao().ToString("F1");
                SfocLimitAcumuladoTextBox.Text = _repository.GetSfocLimitAcumuladoPadrao().ToString("F1");

                // PCI (Heat Rate)
                PciTextBox.Text = _appConfigService.GetPci().ToString("F2");

                LastUpdateText.Text = DateTime.Now.ToString("dd/MM/yyyy HH:mm");
                StatusText.Text = "";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao carregar configurações: {ex.Message}", "Erro",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Validações
                if (!ValidateInputs(out string errorMessage))
                {
                    MessageBox.Show(errorMessage, "Validação", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // Salvar Óleo Lubrificante
                _repository.SetNivelMaxCarterCm(double.Parse(NivelMaxCarterTextBox.Text));
                _repository.SetNivelMinCarterCm(double.Parse(NivelMinCarterTextBox.Text));
                _repository.SetFatorCmParaLitrosLO(double.Parse(FatorCmLitrosTextBox.Text));

                // Salvar Parâmetros de Projeto (Globais)
                _repository.SetPotenciaNominalGlobal(double.Parse(PotenciaGlobalTextBox.Text));
                _repository.SetConsumoIdealGlobal(double.Parse(ConsumoIdealGlobalTextBox.Text));

                // Salvar Combustível (LFO = Diesel)
                _repository.SetDensidadeLFOKgDm3(double.Parse(DensidadeLFOTextBox.Text));
                _repository.SetDensidadeHFOKgDm3(double.Parse(DensidadeHFOTextBox.Text));
                _repository.SetDensidadeLubrificanteKgDm3(double.Parse(DensidadeLubrificanteTextBox.Text));
                _repository.SetDensidadeBorraKgDm3(double.Parse(DensidadeBorraTextBox.Text));

                // Salvar Tanques HFO
                _repository.SetLastroHFOTanque1M3(double.Parse(LastroHFOTanque1TextBox.Text));
                _repository.SetLastroHFOTanque2M3(double.Parse(LastroHFOTanque2TextBox.Text));
                _repository.SetLastroHFOTanqueInterM3(double.Parse(LastroHFOTanqueInterTextBox.Text));
                _repository.SetLastroHFOTanqueDiarioM3(double.Parse(LastroHFOTanqueDiarioTextBox.Text));
                
                // Salvar Tanque LFO
                _repository.SetLastroTanqueLFOM3(double.Parse(LastroLFOTextBox.Text));

                // Salvar SFOC
                _repository.SetSfocLimitPadrao(double.Parse(SfocLimitPadraoTextBox.Text));
                _repository.SetSfocLimitAcumuladoPadrao(double.Parse(SfocLimitAcumuladoTextBox.Text));

                // Salvar PCI
                _appConfigService.SetPci(decimal.Parse(PciTextBox.Text));

                // Salvar preferências de unidades
                if (_unitsPreferences != null)
                {
                    if (this.FindName("EnergyUnitCombo") is ComboBox energyCombo)
                    {
                        _unitsPreferences.EnergyUnitPreference = energyCombo.SelectedIndex == 0 
                            ? UnitsPreferences.EnergyUnit.MW 
                            : UnitsPreferences.EnergyUnit.kW;
                    }
                    if (this.FindName("FuelUnitCombo") is ComboBox fuelCombo)
                    {
                        _unitsPreferences.FuelUnitPreference = fuelCombo.SelectedIndex == 0
                            ? UnitsPreferences.FuelConsumptionUnit.kgMW
                            : UnitsPreferences.FuelConsumptionUnit.gkW;
                    }
                    _unitsPreferences.Save();
                }

                LastUpdateText.Text = DateTime.Now.ToString("dd/MM/yyyy HH:mm");
                StatusText.Text = "✓ Salvo com sucesso!";
                StatusText.Foreground = System.Windows.Media.Brushes.Green;

                MessageBox.Show(
                    "Configurações operacionais salvas com sucesso!\n\n" +
                    "Os novos valores serão aplicados nos cálculos e relatórios do RDO:\n" +
                    "• Unidades de medida (MW/kW, kg/MW, g/kW) em todo o sistema\n" +
                    "• Densidades LFO, HFO, Oleo Lubrificante e Borra nas conversoes\n" +
                    "• Níveis do carter nas tabelas de reposição de LO\n" +
                    "• Lastros dos tanques nos cálculos de volume\n" +
                    "• Limites SFOC diário e acumulado nos relatórios por UG\n" +
                    "• Parâmetros de projeto por UG (Potência e Consumo) para análises v2.0\n" +
                    "• PCI (Heat Rate) e Fator de Degradação",
                    "Sucesso",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar configurações: {ex.Message}", "Erro",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private bool ValidateInputs(out string errorMessage)
        {
            errorMessage = string.Empty;

            // Validar Óleo Lubrificante
            if (!double.TryParse(NivelMaxCarterTextBox.Text, out double nivelMax) || nivelMax <= 0)
            {
                errorMessage = "Nível máximo do carter deve ser um número positivo.";
                return false;
            }

            if (!double.TryParse(NivelMinCarterTextBox.Text, out double nivelMin) || nivelMin <= 0)
            {
                errorMessage = "Nível mínimo do carter deve ser um número positivo.";
                return false;
            }

            if (nivelMin >= nivelMax)
            {
                errorMessage = "Nível mínimo deve ser menor que o nível máximo.";
                return false;
            }

            if (!double.TryParse(FatorCmLitrosTextBox.Text, out double fator) || fator <= 0)
            {
                errorMessage = "Fator de conversão deve ser um número positivo.";
                return false;
            }

            // Validar Parâmetros de Projeto
            if (!double.TryParse(PotenciaGlobalTextBox.Text, out double potGlobal) || potGlobal <= 0)
            {
                errorMessage = "Potência Nominal das UGs deve ser um número positivo.";
                return false;
            }

            if (!double.TryParse(ConsumoIdealGlobalTextBox.Text, out double consGlobal) || consGlobal <= 0)
            {
                errorMessage = "Consumo Idel das UGs deve ser um número positivo.";
                return false;
            }

            // Validar Combustível (LFO)
            if (!double.TryParse(DensidadeLFOTextBox.Text, out double densidadeLFO) || densidadeLFO <= 0)
            {
                errorMessage = "Densidade do LFO/Diesel deve ser um número positivo.";
                return false;
            }

            if (!double.TryParse(DensidadeHFOTextBox.Text, out double densidadeHFO) || densidadeHFO <= 0)
            {
                errorMessage = "Densidade do HFO deve ser um número positivo.";
                return false;
            }

            if (!double.TryParse(DensidadeLubrificanteTextBox.Text, out double densidadeLubrificante) || densidadeLubrificante <= 0)
            {
                errorMessage = "Densidade do óleo lubrificante deve ser um número positivo.";
                return false;
            }

            if (!double.TryParse(DensidadeBorraTextBox.Text, out double densidadeBorra) || densidadeBorra <= 0)
            {
                errorMessage = "Densidade da borra deve ser um número positivo.";
                return false;
            }

            // Validar Tanques HFO
            if (!double.TryParse(LastroHFOTanque1TextBox.Text, out double lastroHFO1) || lastroHFO1 < 0)
            {
                errorMessage = "Lastro do HFO Tanque 1 deve ser um número não-negativo.";
                return false;
            }

            if (!double.TryParse(LastroHFOTanque2TextBox.Text, out double lastroHFO2) || lastroHFO2 < 0)
            {
                errorMessage = "Lastro do HFO Tanque 2 deve ser um número não-negativo.";
                return false;
            }

            if (!double.TryParse(LastroHFOTanqueInterTextBox.Text, out double lastroHFOInter) || lastroHFOInter < 0)
            {
                errorMessage = "Lastro do HFO Tanque Intermediário deve ser um número não-negativo.";
                return false;
            }

            if (!double.TryParse(LastroHFOTanqueDiarioTextBox.Text, out double lastroHFODiario) || lastroHFODiario < 0)
            {
                errorMessage = "Lastro do HFO Tanque Diário deve ser um número não-negativo.";
                return false;
            }

            // Validar Tanque LFO
            if (!double.TryParse(LastroLFOTextBox.Text, out double lastroLFO) || lastroLFO < 0)
            {
                errorMessage = "Lastro do tanque de LFO deve ser um número não-negativo.";
                return false;
            }

            // Validar Limite SFOC
            if (!double.TryParse(SfocLimitPadraoTextBox.Text, out double sfocLimit) || sfocLimit <= 0)
            {
                errorMessage = "Limite SFOC padrão deve ser um número positivo (kg/MWh).";
                return false;
            }

            if (!double.TryParse(SfocLimitAcumuladoTextBox.Text, out double sfocAcumuladoLimit) || sfocAcumuladoLimit <= 0)
            {
                errorMessage = "Limite SFOC acumulado deve ser um número positivo (kg/MWh).";
                return false;
            }

            // Validar PCI
            if (!decimal.TryParse(PciTextBox.Text, out decimal pciLimit) || pciLimit <= 0)
            {
                errorMessage = "O valor do Poder Calorífico Inferior (PCI) deve ser um número positivo (>0).";
                return false;
            }

            return true;
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            NavigationService?.GoBack();
        }

        private void EnergyUnitCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Apenas marca que houve mudança - o salvamento ocorre quando clicar em "Salvar"
            if (_unitsPreferences != null && StatusText != null)
            {
                StatusText.Text = "⚠ Alterações não salvas";
                StatusText.Foreground = System.Windows.Media.Brushes.Orange;
            }
        }

        private void FuelUnitCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Apenas marca que houve mudança - o salvamento ocorre quando clicar em "Salvar"
            if (_unitsPreferences != null && StatusText != null)
            {
                StatusText.Text = "⚠ Alterações não salvas";
                StatusText.Foreground = System.Windows.Media.Brushes.Orange;
            }
        }
    }
}
