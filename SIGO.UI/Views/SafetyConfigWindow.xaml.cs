using System;
using System.Windows;
using System.Windows.Controls;
using SIGO.Data;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    public partial class SafetyConfigWindow : Window
    {
        private readonly SafetyService _safetyService;

        public SafetyConfigWindow(DatabaseManager db)
        {
            InitializeComponent();
            _safetyService = new SafetyService(db);
            LoadCounters();
        }

        private void LoadCounters()
        {
            try
            {
                var counters = _safetyService.GetCurrentCounters();
                TxtDiasAmb.Text = counters["seg_dias_amb"].ToString();
                TxtDiasCom.Text = counters["seg_dias_com"].ToString();
                TxtAcidSem.Text = counters["seg_acid_sem"].ToString();
                TxtAcidCom.Text = counters["seg_acid_com"].ToString();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao carregar contadores: {ex.Message}");
            }
        }

        private void SaveCounter_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string key)
            {
                try
                {
                    string valStr = GetTextBoxByKey(key).Text;
                    if (int.TryParse(valStr, out int val))
                    {
                        _safetyService.UpdateCounter(key, val);
                        MessageBox.Show("Contador atualizado com sucesso!", "Sucesso");
                    }
                    else
                    {
                        MessageBox.Show("Valor inválido. Insira um número inteiro.", "Erro");
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Erro ao salvar: {ex.Message}");
                }
            }
        }

        private void ResetCounter_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string key)
            {
                var result = MessageBox.Show($"Deseja realmente zerar o contador '{GetDescriptionByKey(key)}'?", "Confirmar Reset", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        _safetyService.ResetCounter(key);
                        GetTextBoxByKey(key).Text = "0";
                        MessageBox.Show("Contador resetado com sucesso!", "Sucesso");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Erro ao resetar: {ex.Message}");
                    }
                }
            }
        }

        private TextBox GetTextBoxByKey(string key)
        {
            return key switch
            {
                "seg_dias_amb" => TxtDiasAmb,
                "seg_dias_com" => TxtDiasCom,
                "seg_acid_sem" => TxtAcidSem,
                "seg_acid_com" => TxtAcidCom,
                _ => throw new ArgumentException("Chave inválida")
            };
        }

        private string GetDescriptionByKey(string key)
        {
            return key switch
            {
                "seg_dias_amb" => "Dias sem Acidentes Ambientais",
                "seg_dias_com" => "Dias sem Acidentes com Afastamento",
                "seg_acid_sem" => "Acidentes sem Afastamento",
                "seg_acid_com" => "Acidentes com Afastamento",
                _ => key
            };
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}
