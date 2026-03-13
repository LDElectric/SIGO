using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using OfficeOpenXml;
using SIGO.Auth.Services;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    public partial class MidnightReadingImportPage : Page
    {
        private MidnightReadingRepository _repository;
        private GeneratorReadingRepository _genRepository;
        private DatabaseMaintenanceRepository _databaseMaintenanceRepository;
        private DataTable _importDataTable;
        private List<DateTime> _foundDates = new();
        private List<ImportRow> _rawRows = new();
        private HashSet<string> _selectedColumnNames = new();
        private readonly SessionManager? _sessionManager;
        private readonly Dictionary<string, TemplateItemDef> _templateByKey = new(StringComparer.OrdinalIgnoreCase);
        private readonly DieselControleRepository _dieselControleRepository;
        private readonly ControleResiduosOleososRepository _residuosRepository;
        private readonly RepOleoRepository _repOleoRepository;
        private int _ignoredRowsCount;
        private readonly HashSet<string> _ignoredTemplateKeys = new(StringComparer.OrdinalIgnoreCase);

        public MidnightReadingImportPage()
        {
            InitializeComponent();
            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null)
            {
                throw new InvalidOperationException("DatabaseManager não inicializado");
            }

            _repository = new MidnightReadingRepository(dbManager);
            _genRepository = new GeneratorReadingRepository(dbManager);
            _databaseMaintenanceRepository = new DatabaseMaintenanceRepository(dbManager);
            _dieselControleRepository = new DieselControleRepository(dbManager);
            _residuosRepository = new ControleResiduosOleososRepository(dbManager);
            _repOleoRepository = new RepOleoRepository(dbManager);
            _importDataTable = new DataTable();
            _sessionManager = Application.Current.TryFindResource("SessionManager") as SessionManager;
        }

        private sealed class TemplateItemDef
        {
            public string Group { get; init; } = string.Empty;
            public string Desc { get; init; } = string.Empty;
            public bool DefaultZero { get; init; } = true;
            public bool IsTextual { get; init; }
        }

        private static string BuildTemplateKey(string group, string desc)
        {
            return $"{NormalizeImportKeyPart(group)}|{NormalizeImportKeyPart(desc)}";
        }

        private static string NormalizeImportKeyPart(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            string normalized = value.Trim().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            foreach (char c in normalized)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(c);
                if (category == UnicodeCategory.NonSpacingMark)
                    continue;

                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(char.ToUpperInvariant(c));
                }
                else
                {
                    sb.Append(' ');
                }
            }

            return Regex.Replace(sb.ToString(), "\\s+", " ").Trim();
        }

        private bool TryGetTemplateDef(string? group, string? desc, out TemplateItemDef? def)
        {
            def = null;
            var key = BuildTemplateKey(group ?? string.Empty, desc ?? string.Empty);
            return _templateByKey.TryGetValue(key, out def);
        }

        private void EnsureTemplateIndex()
        {
            if (_templateByKey.Count > 0)
                return;

            foreach (var t in GetTemplateItems())
            {
                _templateByKey[BuildTemplateKey(t.Group, t.Desc)] = t;
            }
        }

        private void SelectFilesButton_Click(object sender, RoutedEventArgs e)
        {
            var openFileDialog = new OpenFileDialog
            {
                Multiselect = true,
                Filter = "Excel files (*.xlsx;*.xlsm)|*.xlsx;*.xlsm"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                ProcessFiles(openFileDialog.FileNames);
            }
        }

        private void ProcessFiles(string[] fileNames)
        {
            _rawRows.Clear();
            _foundDates.Clear();
            _selectedColumnNames.Clear();
            _ignoredRowsCount = 0;
            _ignoredTemplateKeys.Clear();
            EnsureTemplateIndex();
            
            foreach (var file in fileNames)
            {
                try
                {
                    using (var package = new ExcelPackage(new FileInfo(file)))
                    {
                        foreach (var ws in package.Workbook.Worksheets)
                        {
                            ParseWorksheet(ws);
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Erro ao ler {Path.GetFileName(file)}: {ex.Message}");
                }
            }

            _foundDates = _foundDates.Distinct().OrderBy(d => d).ToList();
            BuildDynamicGrid();
            DateCountText.Text = _foundDates.Count.ToString();

            if (_ignoredRowsCount > 0)
            {
                var preview = _ignoredTemplateKeys.Take(8).ToList();
                var previewText = preview.Count > 0
                    ? "\n\nExemplos ignorados:\n- " + string.Join("\n- ", preview)
                    : string.Empty;

                MessageBox.Show(
                    $"Foram ignoradas {_ignoredRowsCount} linha(s) não importáveis para o RDO bruto completo." +
                    "\nUse apenas itens do modelo padrão exportado para garantir a população de todas as seções." +
                    previewText,
                    "Filtro de Itens Importáveis",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        private static bool TryParseImportNumeric(string? valueStr, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(valueStr)) return false;

            string input = valueStr.Trim();

            // Tentativas diretas
            if (double.TryParse(input, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out value))
            {
                return true;
            }

            if (double.TryParse(input, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), out value))
            {
                return true;
            }

            // Normalização por heurística do último separador
            bool negative = input.StartsWith("-");
            int separatorCount = input.Count(c => c == '.' || c == ',');
            int lastDot = input.LastIndexOf('.');
            int lastComma = input.LastIndexOf(',');
            int lastSep = Math.Max(lastDot, lastComma);

            string digitsOnly = new string(input.Where(char.IsDigit).ToArray());
            if (digitsOnly.Length == 0) return false;

            if (lastSep >= 0)
            {
                int fractionalDigits = input.Skip(lastSep + 1).Count(char.IsDigit);

                // Único separador + 3 dígitos no final tende a ser milhar (19.365)
                if (!(separatorCount == 1 && fractionalDigits == 3))
                {
                    if (fractionalDigits > 0 && fractionalDigits < digitsOnly.Length)
                    {
                        string integerPart = digitsOnly.Substring(0, digitsOnly.Length - fractionalDigits);
                        string fractionPart = digitsOnly.Substring(digitsOnly.Length - fractionalDigits);
                        string normalized = $"{integerPart}.{fractionPart}";
                        if (negative) normalized = "-" + normalized;

                        return double.TryParse(normalized,
                            System.Globalization.NumberStyles.Any,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out value);
                    }
                }
            }

            string integerNormalized = negative ? "-" + digitsOnly : digitsOnly;
            return double.TryParse(integerNormalized,
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture,
                out value);
        }

        private void ParseWorksheet(ExcelWorksheet ws)
        {
            int rowCount = ws.Dimension?.End.Row ?? 0;
            if (rowCount < 2) return;

            // Tenta obter a data do nome da aba (ex: "01-12-2024")
            DateTime? sheetDate = null;
            if (DateTime.TryParse(ws.Name, out DateTime sd))
            {
                sheetDate = sd;
            }

            for (int row = 2; row <= rowCount; row++)
            {
                var dateVal = ws.Cells[row, 1].Value;
                var group = ws.Cells[row, 2].Text;
                var item = ws.Cells[row, 3].Text;
                var value = ws.Cells[row, 4].Value;

                if (string.IsNullOrWhiteSpace(item)) continue;

                // Fallback for empty Group to prevent DB Constraint/Crash
                if (string.IsNullOrWhiteSpace(group)) group = "GERAL";

                DateTime date = DateTime.MinValue;
                bool parsed = false;

                // 1. Tenta pegar a data da coluna A
                if (dateVal != null)
                {
                    if (dateVal is DateTime dt) { date = dt; parsed = true; }
                    else if (dateVal is double d) { try { date = DateTime.FromOADate(d); parsed = true; } catch { } }
                    else if (DateTime.TryParse(dateVal.ToString(), out DateTime dParsed)) { date = dParsed; parsed = true; }
                }

                // 2. Se falhar, usa a data da aba (se existir)
                if (!parsed && sheetDate.HasValue)
                {
                    date = sheetDate.Value;
                    parsed = true;
                }

                if (parsed)
                {
                    if (!TryGetTemplateDef(group, item, out var templateDef) || templateDef == null)
                    {
                        _ignoredRowsCount++;
                        _ignoredTemplateKeys.Add($"{group} | {item}");
                        continue;
                    }

                    date = date.Date;
                    _foundDates.Add(date);
                    
                    // Normaliza o valor numérico se possível
                    string valStr = "";
                    if (value is double dVal)
                    {
                        valStr = dVal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        valStr = value?.ToString() ?? string.Empty;
                    }

                    _rawRows.Add(new ImportRow
                    {
                        Date = date,
                        Group = templateDef.Group,
                        Item = templateDef.Desc,
                        Value = valStr
                    });
                }
            }
        }

        private void BuildDynamicGrid()
        {
            while (PreviewGrid.Columns.Count > 1) PreviewGrid.Columns.RemoveAt(1);

            _importDataTable = new DataTable();
            _importDataTable.Columns.Add("ItemDescription");
            _importDataTable.Columns.Add("Group");

            foreach (var date in _foundDates)
            {
                // WPF Binding Path cannot contain '/', so we use '_' for the internal column name
                string colHeader = date.ToString("dd/MM/yyyy");
                string colBind = $"Col_{date.ToString("dd_MM_yyyy")}";

                _importDataTable.Columns.Add(colBind);
                _selectedColumnNames.Add(colHeader);

                var headerStack = new StackPanel { Orientation = Orientation.Horizontal };
                var cb = new CheckBox { IsChecked = true, Margin = new Thickness(0, 0, 5, 0), Tag = colHeader };
                cb.Checked += (s, e) => _selectedColumnNames.Add((string)((CheckBox)s).Tag);
                cb.Unchecked += (s, e) => _selectedColumnNames.Remove((string)((CheckBox)s).Tag);
                
                headerStack.Children.Add(cb);
                headerStack.Children.Add(new TextBlock { Text = colHeader });

                var column = new DataGridTextColumn
                {
                    Header = headerStack,
                    Binding = new Binding(colBind),
                    Width = 130
                };
                PreviewGrid.Columns.Add(column);
            }

            var templateItems = GetTemplateItems();
            _templateByKey.Clear();
            foreach (var t in templateItems)
            {
                _templateByKey[BuildTemplateKey(t.Group, t.Desc)] = t;
            }

            var items = templateItems
                .Select(t => new { Item = t.Desc, Group = t.Group })
                .Concat(_rawRows.Select(r => new { Item = r.Item, Group = string.IsNullOrWhiteSpace(r.Group) ? "GERAL" : r.Group }))
                .Distinct()
                .OrderBy(x => x.Group)
                .ThenBy(x => x.Item)
                .ToList();

            foreach (var it in items)
            {
                DataRow dr = _importDataTable.NewRow();
                dr["ItemDescription"] = it.Item;
                dr["Group"] = string.IsNullOrWhiteSpace(it.Group) ? "GERAL" : it.Group;

                TryGetTemplateDef(it.Group, it.Item, out var templateDef);

                foreach (var date in _foundDates)
                {
                    string colBind = $"Col_{date.ToString("dd_MM_yyyy")}";
                    var val = _rawRows.FirstOrDefault(r => r.Item == it.Item && r.Date == date)?.Value;
                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        dr[colBind] = val;
                    }
                    else if (templateDef?.DefaultZero == true)
                    {
                        dr[colBind] = "0";
                    }
                    else
                    {
                        dr[colBind] = "-";
                    }
                }
                _importDataTable.Rows.Add(dr);
            }

            PreviewGrid.ItemsSource = _importDataTable.DefaultView;
        }

        private void SelectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var col in PreviewGrid.Columns)
            {
                if (col.Header is StackPanel sp && sp.Children[0] is CheckBox cb)
                    cb.IsChecked = true;
            }
        }

        private void DeselectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (var col in PreviewGrid.Columns)
            {
                if (col.Header is StackPanel sp && sp.Children[0] is CheckBox cb)
                    cb.IsChecked = false;
            }
        }

        private async void ConfirmImportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_importDataTable.Rows.Count == 0) return;
            if (!_selectedColumnNames.Any())
            {
                MessageBox.Show("Nenhuma data selecionada para importação.");
                return;
            }

            // Validação prévia dos dados antes de tentar importar
            var validationErrors = ValidateImportData();
            if (validationErrors.Any())
            {
                string errorMessage = "Erros encontrados nos dados de importação:\n\n";
                int errorCount = 0;
                foreach (var error in validationErrors.Take(10)) // Mostrar até 10 erros
                {
                    errorMessage += $"• {error}\n";
                    errorCount++;
                }
                if (validationErrors.Count > 10)
                {
                    errorMessage += $"\n... e mais {validationErrors.Count - 10} erros.";
                }
                errorMessage += "\n\nPor favor, corrija os dados no arquivo Excel e tente novamente.";
                MessageBox.Show(errorMessage, "Erros de Validação", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirmResult = MessageBox.Show($"Deseja importar dados para {_selectedColumnNames.Count} datas selecionadas?", "Confirmar Importação", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirmResult != MessageBoxResult.Yes) return;

            // Mostrar barra de progresso e desabilitar botões
            ProgressContainer.Visibility = Visibility.Visible;
            ConfirmImportButton.IsEnabled = false;
            CancelButton.IsEnabled = false;
            SelectFilesButton.IsEnabled = false;

            int savedCount = 0;
            int itemCount = 0;
            int totalDates = _selectedColumnNames.Count;

            System.Diagnostics.Debug.WriteLine($"[Import] Starting import. Rows={_importDataTable.Rows.Count} SelectedDates={_selectedColumnNames.Count}");
            try
            {
                var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                int currentDate = 0;
                foreach (var dateStr in _selectedColumnNames)
                {
                    currentDate++;
                    
                    // Atualizar UI de progresso
                    var progress = (double)currentDate / totalDates * 100;
                    ImportProgressBar.Value = progress;
                    ProgressPercentage.Text = $"{progress:F0}%";
                    ProgressText.Text = $"Importando {dateStr} ({currentDate} de {totalDates})...";
                    StatusMessage.Text = $"Processando data {currentDate} de {totalDates}...";
                    
                    // Forçar atualização da UI
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);

                    DateTime date = DateTime.Parse(dateStr);
                    int currentUserId = _sessionManager?.CurrentSession?.UserId ?? 1;
                    var (sessionId, _) = _repository.EnsureSession(date, currentUserId);
                    
                    // Reconstruct internal column name for DataTable access
                    string colBind = $"Col_{date.ToString("dd_MM_yyyy")}";

                    var sessionReadings = new List<MidnightReadingValue>();
                    var numericReadingsByKey = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

                    foreach (DataRow row in _importDataTable.Rows)
                    {
                        var itemDesc = row["ItemDescription"].ToString();
                        // Garantir que Group nunca seja nul com fallback "GERAL"
                        var group = row["Group"]?.ToString();
                        if (string.IsNullOrWhiteSpace(group)) group = "GERAL";

                        var valueStr = row[colBind]?.ToString();
                        if (string.IsNullOrEmpty(itemDesc)) continue;

                        TryGetTemplateDef(group, itemDesc, out var templateDef);
                        bool shouldDefaultZero = templateDef?.DefaultZero ?? true;
                        bool isTextual = templateDef?.IsTextual ?? false;

                        if (string.IsNullOrWhiteSpace(valueStr) || valueStr == "-")
                        {
                            if (shouldDefaultZero && !isTextual)
                            {
                                valueStr = "0";
                            }
                            else
                            {
                                continue;
                            }
                        }

                        var reading = new MidnightReadingValue 
                        { 
                            Item = itemDesc, 
                            Group = group, // Field: GROUP (mapped to DB field 'category')
                            TagName = GetTagName(itemDesc) 
                        };
                        
                        if (TryParseImportNumeric(valueStr, out double parsedVal))
                        {
                            reading.CurrentDayValue = parsedVal;
                            // Preserva texto original para exibição fiel quando necessário
                            reading.CurrentDayText = valueStr?.Trim();
                            numericReadingsByKey[BuildTemplateKey(group, itemDesc)] = parsedVal;
                        }
                        else
                        {
                            if (shouldDefaultZero && !isTextual)
                            {
                                reading.CurrentDayValue = 0d;
                                reading.CurrentDayText = "0";
                                numericReadingsByKey[BuildTemplateKey(group, itemDesc)] = 0d;
                            }
                            else
                            {
                                reading.CurrentDayText = valueStr ?? string.Empty;
                            }
                            System.Diagnostics.Debug.WriteLine($"[Import] Falha ao parsear valor: '{valueStr}' para o item '{itemDesc}'");
                        }

                        sessionReadings.Add(reading);
                        itemCount++;
                    }

                    // SALVAMENTO EM LOTE (Batch) com Transação - ALTA PERFORMANCE
                    try
                    {
                        _repository.SaveReadings(sessionId, sessionReadings);
                    }
                    catch (System.Data.SQLite.SQLiteException sqlEx)
                    {
                        if (sqlEx.Message.Contains("NOT NULL") && sqlEx.Message.Contains("category"))
                        {
                            throw new InvalidOperationException(
                                $"Erro ao salvar leituras: Algum item possui GRUPO/Categoria vazio ou inválido. " +
                                $"Todos os itens requerem um GRUPO válido.", sqlEx);
                        }
                        throw;
                    }

                    // Processar e salvar leituras de gerador (UGs)
                    try
                    {
                        var genReadings = SIGO.Core.Services.UgDataProcessor.MapToGeneratorReadings(sessionReadings, sessionId);
                        if (genReadings.Any())
                        {
                            // DEBUG: Log detalhado para diagnóstico
                            int fluxCount = genReadings.Count(g => g.Fluxometro_KG.HasValue && g.Fluxometro_KG > 0);
                            int sepCount = genReadings.Count(g => g.SeparadorLub.HasValue && g.SeparadorLub > 0);
                            int carterCount = genReadings.Count(g => g.NivelCarter_CM.HasValue);
                            System.Diagnostics.Debug.WriteLine($"[Import UG] {date:d}: {genReadings.Count} UGs mapeadas, Flux={fluxCount}, Sep={sepCount}, Carter={carterCount}");
                            
                            foreach (var g in genReadings.Take(3))
                            {
                                System.Diagnostics.Debug.WriteLine($"  UG{g.GeneratorNumber}: Flux={g.Fluxometro_KG}, Sep={g.SeparadorLub}, Carter={g.NivelCarter_CM}, Gen={g.Gen_kWh}, HMR={g.HMR_1}");
                            }
                            
                            _genRepository.SaveReadings(genReadings);
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine($"[Import UG] {date:d}: NENHUMA UG mapeada! Verificar regex em UgDataProcessor.");
                        }
                    }
                    catch (Exception ex)
                    {
                        // Log ou aviso silencioso - não interromper importação principal se falhar processamento de UG
                        System.Diagnostics.Debug.WriteLine($"Erro ao processar UGs para {date:d}: {ex.Message}");
                    }

                    UpsertControlTablesForDate(date, currentUserId, numericReadingsByKey);

                    savedCount++;
                    
                    // CRÍTICO: Marcar sessão como completa para que o RDO a encontre
                    _repository.SetSessionCompleted(date, true);

                    // Backup automático ao finalizar cada dia operacional importado
                    try
                    {
                        _databaseMaintenanceRepository.CreateOperationalDayBackup(date);
                    }
                    catch (Exception backupEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Import] Erro no backup automático de {date:dd/MM/yyyy}: {backupEx.Message}");
                    }

                    // Materialização consolidada (espelho/facts) para dias importados
                    try
                    {
                        if (dbManager != null)
                        {
                            var migrator = new RdoPreCalculatedDataMigrator(dbManager);
                            await migrator.MigrateDateAsync(date);

                            var snapshotService = new RdoSnapshotService(dbManager);
                            await snapshotService.HydrateAllAsync(date, isPreview: false);

                            var materializationService = new RdoConsolidatedMaterializationService(dbManager);
                            await materializationService.MaterializeAsync(date);
                        }
                    }
                    catch (Exception materializeEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Import] Erro ao materializar consolidado de {date:dd/MM/yyyy}: {materializeEx.Message}");
                    }
                }
                
                // Importação concluída
                ImportProgressBar.Value = 100;
                ProgressPercentage.Text = "100%";
                ProgressText.Text = "Importação concluída!";
                StatusMessage.Text = $"✓ Importação concluída com sucesso!";
                StatusMessage.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(5, 150, 105));
                
                await System.Threading.Tasks.Task.Delay(1000); // Mostrar mensagem de sucesso por 1 segundo
                
                MessageBox.Show($"Importação concluída com sucesso!\nDatas processadas: {savedCount}\nItens importados: {itemCount}", "Sucesso", MessageBoxButton.OK, MessageBoxImage.Information);
                NavigationService.GoBack();
            }
            catch (Exception ex)
            {
                string errorMsg = $"Erro durante a importação: {ex.Message}";
                if (ex.InnerException != null)
                {
                    errorMsg += $"\n\nDetalhes: {ex.InnerException.Message}";
                }

                if (ex.Message.Contains("FOREIGN KEY", StringComparison.OrdinalIgnoreCase) ||
                    (ex.InnerException?.Message?.Contains("FOREIGN KEY", StringComparison.OrdinalIgnoreCase) ?? false))
                {
                    errorMsg += "\n\nCausa provável: vínculo de sessão com usuário inválido na tabela legada 'usuarios' (FK usuario_id)." +
                                "\nA importação usa MidnightReadingSessions -> usuarios(id).";
                }
                
                StatusMessage.Text = "✗ Erro na importação";
                StatusMessage.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));
                ProgressText.Text = "Importação falhou";
                
                MessageBox.Show(errorMsg, "Erro na Importação", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                // Reabilitar botões
                ConfirmImportButton.IsEnabled = true;
                CancelButton.IsEnabled = true;
                SelectFilesButton.IsEnabled = true;
            }
        }

        private List<string> ValidateImportData()
        {
            var errors = new List<string>();
            int rowNum = 2; // Start from row 2 (after header)

            foreach (DataRow row in _importDataTable.Rows)
            {
                var itemDesc = row["ItemDescription"]?.ToString();
                var group = row["Group"]?.ToString();

                // Validar Item Description (mapeado para TagName)
                if (string.IsNullOrWhiteSpace(itemDesc))
                {
                    errors.Add($"Linha {rowNum}: ITEM / DESCRIÇÃO está vazio");
                }

                // Validar Group/Category (será salvo como 'category' no BD)
                if (string.IsNullOrWhiteSpace(group))
                {
                    if (!string.IsNullOrWhiteSpace(itemDesc))
                    {
                        errors.Add($"Linha {rowNum}: GRUPO/Categoria está vazio para o item '{itemDesc}'");
                    }
                }

                rowNum++;
            }

            return errors;
        }

        private string GetTagName(string desc)
        {
            return SIGO.Core.Helpers.TagHelper.GetTagName(desc);
        }

        private void ExportTemplate_Click(object sender, RoutedEventArgs e)
        {
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "Excel files (*.xlsx)|*.xlsx",
                FileName = "modelo_import_historico.xlsx"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                try
                {
                    using (var package = new ExcelPackage())
                    {
                        var worksheet = package.Workbook.Worksheets.Add("Leituras");
                        worksheet.Cells[1, 1].Value = "DATA";
                        worksheet.Cells[1, 2].Value = "GRUPO";
                        worksheet.Cells[1, 3].Value = "ITEM / DESCRIÇÃO";
                        worksheet.Cells[1, 4].Value = "VALOR";

                        using (var range = worksheet.Cells[1, 1, 1, 4])
                        {
                            range.Style.Font.Bold = true;
                            range.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                            range.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
                        }

                        var items = GetTemplateItems();
                        int row = 2;
                        const string datePlaceholder = "dd/mm/aaaa";
                        foreach (var item in items)
                        {
                            worksheet.Cells[row, 1].Value = datePlaceholder;
                            worksheet.Cells[row, 2].Value = item.Group;
                            worksheet.Cells[row, 3].Value = item.Desc;
                            worksheet.Cells[row, 4].Value = string.Empty;
                            row++;
                        }

                        worksheet.Cells.AutoFitColumns();
                        package.SaveAs(new FileInfo(saveFileDialog.FileName));
                    }
                    MessageBox.Show("Modelo exportado com sucesso!", "Sucesso", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Erro ao exportar modelo: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private List<TemplateItemDef> GetTemplateItems()
        {
            var list = new List<TemplateItemDef>();
            void AddG(string g, string[] its, bool defaultZero = true, bool isTextual = false)
            {
                foreach (var i in its)
                {
                    list.Add(new TemplateItemDef
                    {
                        Group = g,
                        Desc = i,
                        DefaultZero = defaultZero,
                        IsTextual = isTextual
                    });
                }
            }

            // 1. Medidores de Saída (MWh)
            AddG("Medidores de Saída (MWh)", new[] {
                "BAO 901 active energy, 01G1-A exported MWh",
                "BAO 902 active energy, 01G1-B exported MWh",
                "BAO 903 active energy, 01G2-A exported MWh",
                "BAO 904 active energy, 01G2-B exported MWh",
                "BAA 901 Active energy, exported MWh",
                "BAA 902 Active energy, exported MWh",
                "BAA 903 Active energy, exported MWh",
                "BAA 904 Active energy, exported MWh",
                "AEE 911 active energy (04T2), MWh",
                "AEE 912 active energy, MWh AEB901 TELA WISE",
                "AEE 913 active energy (04T1), MWh",
                "BAE 901 active energy (Alimentador Concessionaria), MWh"
            });

            // 2. HORIMETROS
            var hmr = new List<string>();
            for (int i = 1; i <= 20; i++) hmr.Add($"Horimetro UG {i:D2}");
            AddG("HORIMETROS", hmr.ToArray());

            // 3. NÚMEROS DE PARTIDAS
            var engines = new List<string>();
            for (int i = 1; i <= 20; i++) engines.Add($"Nº de partidas UG {i:D2}");
            AddG("NÚMEROS DE PARTIDAS", engines.ToArray());

            // 4. Geração dos Motores
            var kwh = new List<string>();
            for (int i = 1; i <= 20; i++) kwh.Add($"Gen.{i} kWh(C)");
            AddG("Geração dos Motores", kwh.ToArray());

            // 5. Consumo de Combustivel
            var s01 = new List<string>();
            for (int i = 1; i <= 20; i++) s01.Add($"Gen.{i} kg(C)");
            AddG("Consumo de Combustivel", s01.ToArray());

            // 6. Tanques de Agua
            AddG("Tanques de Agua", new[] {
                "Fire Water & Raw Water Tank Level m ³",
                "Treated water storage tank level, m³"
            });

            // 7. Tanques de HFO (WOIS)
            AddG("Tanques de HFO (WOIS)", new[] {
                "HFO storage tank 1 level, m³",
                "HFO storage tank 2 level, m³",
                "HFO buffer tank level, m³",
                "HFO day tank level, m³"
            });

            // 8. Tanque de LFO (WOIS)
            AddG("Tanque de LFO (WOIS)", new[] {
                "LFO storange tank level, m³"
            });

            /// REMOVIDO: Tanques de Lub Oil (Duplicado no original, mantendo apenas o grupo e completo abaixo)

            // 10. Tanque de Borra
            AddG("Tanque de Borra", new[] {
                "Sludge tank level, m³"
            });

            // 11. Tanques de HFO (Leitura de Campo)
            AddG("Tanques de HFO (Leitura de Campo)", new[] {
                "HFO storage tank 1 level, (Rule) m³",
                "HFO storage tank 1 temperature, ºC",
                "HFO storage tank 2 level, (Rule) m³",
                "HFO storage tank 2 temperature, ºC",
                "HFO day tank level, (Rule) m³",
                "HFO day tank temperature, ºC",
                "HFO buffer tank level, (Rule) m³",
                "HFO buffer tank temperature, ºC"
            });

            // 12. Tanque de LFO (Leitura de Campo)
            AddG("Tanque de LFO (Leitura de Campo)", new[] {
                "LFO storage tank level, (Rule) m³",
                "LFO storage tank temp, ºC"
            });

            // 13. Tanques de Óleo Lubrificante
            AddG("Tanques de Óleo Lubrificante", new[] {
                "New lube oil tank level, m³",
                "Used lube oil tank level, m³", // Trocado de % para m³ conforme solicitado
                "Transfer lube oil tank 1 level, %",
                "Transfer lube oil tank 2 level, %"
            });

            // 14. Fluxometro de descarregamento
            AddG("Fluxometro de descarregamento", new[] {
                "PAA 901 HFO cumul.unloading, kg",
                "PAA 902 HFO cumul.unloading, kg",
                "PAA 903 HFO cumul.unloading, kg",
                "PAA 904 HFO cumul.unloading, kg",
                "PAA 904 LFO cumul.unloading, m³"
            });

            // 15. Feeder
            AddG("Feeder", new[] {
                "Feeder HFO cumul., kg",
                "Feeder LFO cumul., kg",
                "Flushing counter feeder"
            });

            // 16. Tanques de Água (Tratamento)
            AddG("Tanques de Água", new[] {
                "Water treatament container Flowmeter water",
                "Fire water & raw water tank level, m³",
                "Treated water storage tank level, m³"
            });

            // 17. Consumo de Combustível ( KG)
            var flux = new List<string>();
            for (int i = 1; i <= 20; i++) flux.Add($"Fluxômetro Engine {i}");
            AddG("Consumo de Combustível ( KG)", flux.ToArray());

            // 18. Horimetro Separadores de Óleo Lubrificante (Lub Oil)
            var sepLub = new List<string>();
            for (int i = 1; i <= 20; i++) sepLub.Add($"Separador Lub {i}");
            AddG("Horimetro Separadores de Óleo Lubrificante (Lub Oil)", sepLub.ToArray());

            // 19. Nível do Carter (cm)
            var carter = new List<string>();
            for (int i = 1; i <= 20; i++) carter.Add($"Nivel Carter DG {i}");
            AddG("Nível do Carter (cm)", carter.ToArray());

            // 20. Separadores de Óleo Pesado (HFO)
            AddG("Separadores de Óleo Pesado (HFO)", new[] {
                "Separador PBB901/1", "Separador PBB901/2", "Separador PBB901/3",
                "Separador PBB902/1", "Separador PBB902/2", "Separador PBB902/3"
            });

            // 21. Fluxometro de óleo lubrificante novo
            AddG("Fluxometro de óleo lubrificante novo", new[] {
                "Oily treat.house Flowmeter new lub oil, m³"
            });

            // 22. COMPRESSORES HMR
            AddG("COMPRESSORES HMR", new[] {
                "TSA 901 D01 Comp. Start Air HRM, h",
                "TSA 901 D02 Comp. Start Air HRM, h",
                "TSA 902 D01 Comp. Start Air HRM, h",
                "TSA 902 D02 Comp. Start Air HRM, h",
                "TCA 901 Comp. Control Air HRM, h",
                "TCA 902 Comp. Control Air HRM, h",
                "TCA 903 Comp. Control Air HRM, h"
            });

            // 23. Caldeira Auxiliar
            AddG("Caldeira Auxiliar", new[] {
                "RCE 901 Hours Auxiliar Boiler, h",
                "LFO Abastecido RCE 901, Litros"
            });

            // 24. Bomba de Incêndio
            AddG("Bomba de Incêndio", new[] { "Hours Bomba de Incêndio, h" });

            // 25. Black Start
            AddG("Black Start", new[] { "Hours Black Start" });

            // 26. LAVAGEM DE TURBINAS
            var lavagem = new List<string>();
            for (int i = 1; i <= 20; i++) lavagem.Add($"horas para lavagem de TC UG{i:D2}");
            AddG("LAVAGEM DE TURBINAS", lavagem.ToArray());

            // 27. STATUS DAS UNIDADES GERADORAS
            var status = new List<string>();
            for (int i = 1; i <= 20; i++) status.Add($"STATUS UG # {i:D2}");
            AddG("STATUS DAS UNIDADES GERADORAS", status.ToArray(), defaultZero: false, isTextual: true);

            // 28. DESCRIÇÃO DE INDISPONIBILIDADE
            var descIndisp = new List<string>();
            for (int i = 1; i <= 20; i++) descIndisp.Add($"DESCRIÇÃO DA INDISPONIBILIDADE UG # {i:D2}");
            AddG("DESCRIÇÃO DE INDISPONIBILIDADE", descIndisp.ToArray(), defaultZero: false, isTextual: true);

            // 29. PREVISÃO DE RETORNO
            var prevRet = new List<string>();
            for (int i = 1; i <= 20; i++) prevRet.Add($"PREVISÃO DE RETORNO UG # {i:D2}");
            AddG("PREVISÃO DE RETORNO", prevRet.ToArray(), defaultZero: false, isTextual: true);

            // 30. ABASTECIMENTO DE ÓLEO LUBRIFICANTE
            var absLub = new List<string>();
            for (int i = 1; i <= 20; i++) absLub.Add($"UG # {i:D2}");
            AddG("ABASTECIMENTO DE ÓLEO LUBRIFICANTE PELOS TANQUES QAM 901 E 902 ( QUANTIDADES EM LITROS )", absLub.ToArray());

            // 31. DADOS DO RRC
            AddG("DADOS DO RRC", new[] {
                "QUANTIDE DE CAMINHÕES DE LFO (DIESEL)",
                "QUANTIDADE DE CAMINHÕES DAX OIL",
                "QUANTIDADE DE CAMINHÕES BR",
                "KG DE ACORDO COM NOTA FISCAL(DAX OIL)",
                "KG DE ACORDO COM NOTA FISCAL(BR)",
                "KG DE ACORDO COM NOTA FISCAL(LFO)"
            });

            // 32. Responsáveis
            AddG("responsaveis pelas leituras", new[] { "Supervisor", "Operador" }, defaultZero: false, isTextual: true);

            // 33. CONTROLES DE BALANCA - RECEBIMENTOS
            AddG("CONTROLES DE BALANCA • HFO", new[] {
                "RECEBIDO DIA KG - BALANCA",
                "RECEBIDO DIA KG - NOTA FISCAL",
                "QUANTIDADE DE CAMINHOES DIA"
            });

            AddG("CONTROLES DE BALANCA • LFO", new[] {
                "RECEBIDO DIA KG - BALANCA",
                "RECEBIDO DIA KG - NOTA FISCAL",
                "QUANTIDADE DE CAMINHOES DIA"
            });

            AddG("CONTROLES DE BALANCA • OLEO LUBRIFICANTE", new[] {
                "RECEBIDO DIA KG - BALANCA",
                "RECEBIDO DIA KG - NOTA FISCAL",
                "QUANTIDADE DE CAMINHOES DIA"
            });

            AddG("CONTROLES DE BALANCA • BORRA", new[] {
                "QUANTIDADE DE CAMINHOES CARREGADOS",
                "KG CARREGADO"
            });

            AddG("CONTROLES DE BALANCA • OLEO USADO", new[] {
                "QUANTIDADE DE CAMINHOES CARREGADOS",
                "KG CARREGADO"
            });

            // 34. CONTROLE DE RESIDUOS OLEOSOS
            AddG("CONTROLE DE RESIDUOS OLEOSOS • BORRA", new[] {
                "BORRA - REGUA INICIAL",
                "BORRA - REGUA FINAL"
            });
            AddG("CONTROLE DE RESIDUOS OLEOSOS • OLEO USADO", new[] {
                "OLEO USADO - REGUA INICIAL",
                "OLEO USADO - REGUA FINAL"
            });

            // 35. CONTROLE DE DIESEL
            AddG("CONTROLE DE DIESEL • CALDEIRA", new[] {
                "CALDEIRA - FLUXOMETRO INICIAL",
                "CALDEIRA - FLUXOMETRO FINAL",
                "CALDEIRA - REGUA INICIAL",
                "CALDEIRA - REGUA FINAL"
            });
            AddG("CONTROLE DE DIESEL • BLACK START", new[] {
                "BLACK START - FLUXOMETRO INICIAL",
                "BLACK START - FLUXOMETRO FINAL"
            });
            AddG("CONTROLE DE DIESEL • INCENDIO", new[] {
                "INCENDIO - CONSUMIDO"
            });
            AddG("CONTROLE DE DIESEL • LIMPEZA", new[] {
                "LIMPEZA - CONSUMIDO"
            });

            return list;
        }

        private double GetNumericValue(Dictionary<string, double> values, string group, string desc)
        {
            return values.TryGetValue(BuildTemplateKey(group, desc), out var value) ? value : 0d;
        }

        private void UpsertControlTablesForDate(DateTime date, int userId, Dictionary<string, double> values)
        {
            UpsertDieselControls(date, userId, values);
            UpsertResidueControls(date, userId, values);
            UpsertRepOleoByUg(date, userId, values);
        }

        private void UpsertDieselControls(DateTime date, int userId, Dictionary<string, double> values)
        {
            var caldeiraList = _dieselControleRepository.GetCaldeiraByMonth(date);
            var caldeira = caldeiraList.FirstOrDefault(x => x.DataOperacional.Date == date.Date)
                ?? new DieselCaldeira { DataOperacional = date.Date, Hora = TimeSpan.Zero, UsuarioId = userId, IsArchived = false, IsLocked = false };
            caldeira.FluxometroInicial = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE DIESEL • CALDEIRA", "CALDEIRA - FLUXOMETRO INICIAL"), CultureInfo.InvariantCulture);
            caldeira.FluxometroFinal = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE DIESEL • CALDEIRA", "CALDEIRA - FLUXOMETRO FINAL"), CultureInfo.InvariantCulture);
            caldeira.ReguaInicial = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE DIESEL • CALDEIRA", "CALDEIRA - REGUA INICIAL"), CultureInfo.InvariantCulture);
            caldeira.ReguaFinal = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE DIESEL • CALDEIRA", "CALDEIRA - REGUA FINAL"), CultureInfo.InvariantCulture);
            caldeira.UsuarioId = userId;
            caldeira.TimestampSistema = DateTime.Now;
            _dieselControleRepository.SaveCaldeira(caldeira);

            var blackList = _dieselControleRepository.GetBlackStartByMonth(date);
            var black = blackList.FirstOrDefault(x => x.DataOperacional.Date == date.Date)
                ?? new DieselBlackStart { DataOperacional = date.Date, Hora = TimeSpan.Zero, UsuarioId = userId, IsArchived = false, IsLocked = false };
            black.FluxometroInicial = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE DIESEL • BLACK START", "BLACK START - FLUXOMETRO INICIAL"), CultureInfo.InvariantCulture);
            black.FluxometroFinal = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE DIESEL • BLACK START", "BLACK START - FLUXOMETRO FINAL"), CultureInfo.InvariantCulture);
            black.UsuarioId = userId;
            black.TimestampSistema = DateTime.Now;
            _dieselControleRepository.SaveBlackStart(black);

            var incendioList = _dieselControleRepository.GetIncendioByMonth(date);
            var incendio = incendioList.FirstOrDefault(x => x.DataOperacional.Date == date.Date)
                ?? new DieselIncendio { DataOperacional = date.Date, Hora = TimeSpan.Zero, UsuarioId = userId, IsArchived = false, IsLocked = false };
            incendio.Consumido = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE DIESEL • INCENDIO", "INCENDIO - CONSUMIDO"), CultureInfo.InvariantCulture);
            incendio.UsuarioId = userId;
            incendio.TimestampSistema = DateTime.Now;
            _dieselControleRepository.SaveIncendio(incendio);

            var limpezaList = _dieselControleRepository.GetLimpezaByMonth(date);
            var limpeza = limpezaList.FirstOrDefault(x => x.DataOperacional.Date == date.Date)
                ?? new DieselLimpeza { DataOperacional = date.Date, Hora = TimeSpan.Zero, UsuarioId = userId, IsArchived = false, IsLocked = false };
            limpeza.Consumido = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE DIESEL • LIMPEZA", "LIMPEZA - CONSUMIDO"), CultureInfo.InvariantCulture);
            limpeza.UsuarioId = userId;
            limpeza.TimestampSistema = DateTime.Now;
            _dieselControleRepository.SaveLimpeza(limpeza);
        }

        private void UpsertResidueControls(DateTime date, int userId, Dictionary<string, double> values)
        {
            var borraList = _residuosRepository.GetBorraByMonth(date);
            var borra = borraList.FirstOrDefault(x => x.DataOperacional.Date == date.Date)
                ?? new ControleResiduoBorra { DataOperacional = date.Date, Hora = TimeSpan.Zero, UsuarioId = userId, IsArchived = false, IsLocked = false };
            borra.ReguaInicial = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE RESIDUOS OLEOSOS • BORRA", "BORRA - REGUA INICIAL"), CultureInfo.InvariantCulture);
            borra.ReguaFinal = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE RESIDUOS OLEOSOS • BORRA", "BORRA - REGUA FINAL"), CultureInfo.InvariantCulture);
            borra.UsuarioId = userId;
            borra.TimestampSistema = DateTime.Now;
            _residuosRepository.SaveBorra(borra);

            var oleoList = _residuosRepository.GetOleoUsadoByMonth(date);
            var oleo = oleoList.FirstOrDefault(x => x.DataOperacional.Date == date.Date)
                ?? new ControleResiduoOleoUsado { DataOperacional = date.Date, Hora = TimeSpan.Zero, UsuarioId = userId, IsArchived = false, IsLocked = false };
            oleo.ReguaInicial = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE RESIDUOS OLEOSOS • OLEO USADO", "OLEO USADO - REGUA INICIAL"), CultureInfo.InvariantCulture);
            oleo.ReguaFinal = Convert.ToDecimal(GetNumericValue(values, "CONTROLE DE RESIDUOS OLEOSOS • OLEO USADO", "OLEO USADO - REGUA FINAL"), CultureInfo.InvariantCulture);
            oleo.UsuarioId = userId;
            oleo.TimestampSistema = DateTime.Now;
            _residuosRepository.SaveOleoUsado(oleo);
        }

        private void UpsertRepOleoByUg(DateTime date, int userId, Dictionary<string, double> values)
        {
            var monthStart = new DateTime(date.Year, date.Month, 1);
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);
            var existing = _repOleoRepository.DataTableToList(_repOleoRepository.GetByPeriodo(monthStart, monthEnd));

            for (int ug = 1; ug <= 20; ug++)
            {
                string desc = $"UG # {ug:D2}";
                double litros = GetNumericValue(values,
                    "ABASTECIMENTO DE ÓLEO LUBRIFICANTE PELOS TANQUES QAM 901 E 902 ( QUANTIDADES EM LITROS )",
                    desc);

                var registro = existing.FirstOrDefault(x => x.DataOperacional.Date == date.Date && x.MotorNumero == ug)
                    ?? new RepOleoLubrificante
                    {
                        DataOperacional = date.Date,
                        Dia = date.Day,
                        Mes = date.ToString("MMMM/yyyy", CultureInfo.GetCultureInfo("pt-BR")),
                        MotorNumero = ug,
                        TipoOleo = "NEW_LUBE_OIL",
                        UsuarioId = userId,
                        IsLocked = false,
                        Validado = true,
                        OrigemOleo = "NEW_LUBE_OIL"
                    };

                registro.QuantidadeLitros = Convert.ToDecimal(litros, CultureInfo.InvariantCulture);
                registro.TimestampSistema = DateTime.Now;
                registro.UsuarioId = userId;

                if (registro.Id > 0)
                {
                    _repOleoRepository.UpdateReposicao(registro);
                }
                else
                {
                    _repOleoRepository.CreateReposicao(registro);
                }
            }
        }


        private void CancelButton_Click(object sender, RoutedEventArgs e) => NavigationService.GoBack();

        private class ImportRow
        {
            public DateTime Date { get; set; }
            public string Group { get; set; } = string.Empty;
            public string Item { get; set; } = string.Empty;
            public string Value { get; set; } = string.Empty;
        }
    }
}
