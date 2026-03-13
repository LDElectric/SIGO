using System;
using System.Collections.ObjectModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class ReposicaoOleoPage : Page
    {
        private readonly RepOleoRepository _repository;
        public ObservableCollection<RepOleoLubrificante> Items { get; } = new();
        public string[] OilTypes { get; } = new[] { "Novo", "Manutencao" };
        private DatePicker? _startDatePicker;
        private DatePicker? _endDatePicker;
        private TextBox? _motorFilterTextBox;

        public ReposicaoOleoPage()
        {
            InitializeComponent();
            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null)
            {
                throw new InvalidOperationException("DatabaseManager nao encontrado no contexto da aplicacao.");
            }
            _repository = new RepOleoRepository(dbManager);

            BindControls();
            if (_startDatePicker != null) _startDatePicker.SelectedDate = DateTime.Today;
            if (_endDatePicker != null) _endDatePicker.SelectedDate = DateTime.Today;

            DataContext = this;
            LoadData();
        }

        private void BindControls()
        {
            _startDatePicker = FindName("StartDatePicker") as DatePicker;
            _endDatePicker = FindName("EndDatePicker") as DatePicker;
            _motorFilterTextBox = FindName("MotorFilterTextBox") as TextBox;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (Items.Count == 0)
            {
                MessageBox.Show("Nao ha registros para salvar.", "Atencao",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            foreach (var item in Items)
            {
                if (!IsValidRow(item))
                {
                    MessageBox.Show("Existem linhas com dados invalidos. Verifique Data e Quantidade.", "Atencao",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                FillDerivedFields(item);

                if (item.Id == 0)
                {
                    item.Id = _repository.CreateReposicao(item);
                }
                else
                {
                    _repository.UpdateReposicao(item);
                }
            }

            MessageBox.Show("Reposicao registrada com sucesso!", "Sucesso",
                MessageBoxButton.OK, MessageBoxImage.Information);

            LoadData();
        }

        private void AddRow_Click(object sender, RoutedEventArgs e)
        {
            Items.Add(new RepOleoLubrificante
            {
                DataOperacional = DateTime.Today,
                TipoOleo = "Novo"
            });
        }

        private void Load_Click(object sender, RoutedEventArgs e)
        {
            LoadData();
        }

        private void ClearFilters_Click(object sender, RoutedEventArgs e)
        {
            if (_startDatePicker != null) _startDatePicker.SelectedDate = DateTime.Today;
            if (_endDatePicker != null) _endDatePicker.SelectedDate = DateTime.Today;
            _motorFilterTextBox?.Clear();
            LoadData();
        }

        private void LoadData()
        {
            DateTime start = _startDatePicker?.SelectedDate ?? DateTime.Today;
            DateTime end = _endDatePicker?.SelectedDate ?? DateTime.Today;

            int motorNumero = 0;
            bool hasMotor = _motorFilterTextBox != null &&
                int.TryParse(_motorFilterTextBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out motorNumero);

            DataTable dt = hasMotor
                ? _repository.GetByMotorEPeriodo(motorNumero, start, end)
                : _repository.GetByPeriodo(start, end);

            Items.Clear();
            foreach (DataRow row in dt.Rows)
            {
                Items.Add(MapToModel(row));
            }
        }

        private static RepOleoLubrificante MapToModel(DataRow row)
        {
            return new RepOleoLubrificante
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                IsLocked = row["is_locked"] != DBNull.Value && Convert.ToInt32(row["is_locked"]) == 1,
                Mes = row["mes"]?.ToString() ?? string.Empty,
                Dia = row["dia"] != DBNull.Value ? Convert.ToInt32(row["dia"]) : null,
                MotorNumero = row["motor_numero"] != DBNull.Value ? Convert.ToInt32(row["motor_numero"]) : null,
                TipoOleo = row["tipo_oleo"]?.ToString() ?? string.Empty,
                QuantidadeLitros = row["quantidade_litros"] != DBNull.Value ? Convert.ToDecimal(row["quantidade_litros"]) : null,
                DensidadeKgL = row["densidade_kg_l"] != DBNull.Value ? Convert.ToDecimal(row["densidade_kg_l"]) : null,
                Fornecedor = row["fornecedor"]?.ToString() ?? string.Empty,
                LoteTankId = row["lote_tank_id"]?.ToString() ?? string.Empty,
                Validado = row["validado"] != DBNull.Value && Convert.ToInt32(row["validado"]) == 1,
                Observacoes = row["observacoes"]?.ToString() ?? string.Empty,
                AssinaturaAutorizado = row["assinatura_autorizado"]?.ToString() ?? string.Empty
            };
        }

        private static void FillDerivedFields(RepOleoLubrificante item)
        {
            item.TimestampSistema = DateTime.Now;
            item.Mes = item.DataOperacional.ToString("MM/yyyy", CultureInfo.InvariantCulture);
            item.Dia = item.DataOperacional.Day;
        }

        private static bool IsValidRow(RepOleoLubrificante item)
        {
            if (item.DataOperacional == default)
            {
                return false;
            }

            if (!item.QuantidadeLitros.HasValue || item.QuantidadeLitros.Value <= 0)
            {
                return false;
            }

            return true;
        }
    }
}
