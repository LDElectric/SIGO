using System;
using System.Collections.Generic;

namespace SIGO.Core.Models
{
    public class UgReportData
    {
        public DateTime ReportDate { get; set; }
        public List<UgReportRow> Rows { get; set; } = new List<UgReportRow>();
        
        // 1.1 Totais Energia Bruta
        public double TotalGeracaoDia { get; set; }
        public double TotalAcumuladoMes { get; set; }
        public double MediaTempOp { get; set; }
        public double MediaPartidas { get; set; }

        // 1.2 Energia Líquida
        public double GeracaoLiquidaDia { get; set; }
        public double PotenciaLiquidaMedia { get; set; }
        public double AcumuladoMesLiquida { get; set; }

        // 1.3 Energia Consumida
        public List<ConsumptionReportRow> ConsumptionRows { get; set; } = new List<ConsumptionReportRow>();
        public List<ConsumptionReportRow> BaoRows { get; set; } = new List<ConsumptionReportRow>(); // Adicionado BAO
        public double TotalConsumoMwh { get; set; }
        public double TotalPotenciaConsumoMw { get; set; }
        public double TotalAcumuladoConsumoKwh { get; set; }

        // Em Standby (Alimentador Concessionaria) - BAE 901
        public StandbyData AlimentadorConcessionariaStandby { get; set; } = new StandbyData();

        // --- Seção 2: COMBUSTÍVEIS ---
        public List<FuelReportRow> FuelRows { get; set; } = new List<FuelReportRow>();
        public double TotalCombustivelMotores { get; set; }
        public GeneralFuelData GeneralFuel { get; set; } = new GeneralFuelData();
        public List<StockReportRow> StockRows { get; set; } = new List<StockReportRow>();
        public double AutonomiaTotalHfo { get; set; }

        // Seção 2.4 - Recebimento de Combustível
        public List<FuelReceivingRow> FuelReceivingRows { get; set; } = new();
        public double TotalRecebidoHfo { get; set; }
        public double TotalRecebidoLfo { get; set; }

        // Seção 3 - Óleo Lubrificante
        public List<LubricatingOilCarterRow> LubOilCarterRows { get; set; } = new();
        public List<LubricatingOilStockRow> LubOilStockRows { get; set; } = new();
        public List<SeparatorRow> LubSeparatorRows { get; set; } = new();
        public LubOilConsumptionData LubOilConsumption { get; set; } = new(); // Adicionado para paridade com JS
        public double TotalLoConsumidoKg { get; set; }
        public double MediaSloc { get; set; }
        public double ConsumoOleoNovoM3 { get; set; }
        public double ConsumoTotalOleoLt { get; set; }
        public double NivelMinimoLoCarter { get; set; } = 14.0;
        public double NivelMaximoLoCarter { get; set; } = 24.5;
        
        // Dados Manuais do Excel (Seção 2.4 e 4)
        public ManualReceiptData ManualReceipt { get; set; } = new ManualReceiptData();
        public OtherInfoData OtherInfo { get; set; } = new OtherInfoData();
    }

    public class ManualReceiptData
    {
        public int CaminhoesHfo { get; set; }
        public double KgMassaHfo { get; set; }
        public int CaminhoesLfo { get; set; }
        public double KgMassaLfo { get; set; }
        public int CaminhoesLo { get; set; }
        public double KgMassaLo { get; set; }
        public int CaminhoesBorra { get; set; }
        public double KgMassaBorra { get; set; }
        public int CaminhoesUsedOil { get; set; }
        public double KgMassaUsedOil { get; set; }

        public int CaminhoesDax { get; set; }
        public int CaminhoesBr { get; set; }
        public double KgNotaDax { get; set; }
        public double KgNotaBr { get; set; }
        public double KgNotaLfo { get; set; }
    }

    public class OtherInfoData
    {
        // Osmose (Fluxômetro)
        public double OsmoseFinal { get; set; }
        public double OsmoseInicial { get; set; }
        public double OsmoseConsumo { get; set; }
        public double OsmoseAcumulado { get; set; }

        // Tanques (Nível)
        public double TanqueBorraFinal { get; set; }
        public double TanqueBorraInicial { get; set; }
        public double TanqueBorraVolume { get; set; } // Consumo ou Volume Variação? Excel col D is "CONSUMO", but for tank? Maybe generated sludge?

        public double TanqueOleoUsadoFinal { get; set; }
        public double TanqueOleoUsadoInicial { get; set; }
        public double TanqueOleoUsadoVolume { get; set; }

        public int AcidentesSemAfastamento { get; set; }
        public int AcidentesComAfastamento { get; set; }
        public int DiasSemAcidentesAmbientais { get; set; }
        public int DiasSemAcidentesAfastamento { get; set; }
    }

    public class FuelReportRow
    {
        public int UgNumber { get; set; }
        public string UgName => $"Unidade Geradora {UgNumber:D2}";
        public double GeracaoAcumulada { get; set; } // WOIS (Kg) SUM cumul
        public double Sfoc { get; set; } // SFOC (kg/MWh)
        public double ConsumoDia { get; set; } // Medidor (Kg)
        public double SfocAcumulado { get; set; }
        public double AcumuladoFluxometro { get; set; } // Cumulative tag
    }

    public class GeneralFuelData
    {
        public double FeederHfoFinal { get; set; }
        public double FeederHfoInicial { get; set; }
        public double ConsumoHfo { get; set; }
        public double AcumuladoHfoMes { get; set; }
        public double SfocHfo { get; set; }

        public double LfoDiferencaFinal { get; set; }
        public double LfoDiferencaInicial { get; set; }
        public double ConsumoLfoDiferenca { get; set; }

        public double LfoFluxometroFinal { get; set; }
        public double LfoFluxometroInicial { get; set; }
        public double ConsumoLfoFluxometro { get; set; }

        public double LfoTransferidoCaldeira { get; set; }
        public double LfoTransferidoCaldeiraAcumulado { get; set; }
        public double LfoTransferidoIncendio { get; set; }
        public double LfoConsumidoCaldeira { get; set; }

        public double MaxSfoc { get; set; }
        public double MinSfoc { get; set; }
        public double MaxSfocAcumulado { get; set; }
        public double MinSfocAcumulado { get; set; }
    }

    public class StockReportRow
    {
        public string Description { get; set; } = string.Empty;
        public double Lastro { get; set; }
        public double VolumeSemLastro { get; set; }
        public double Wois { get; set; }
        public double Final { get; set; }
        public double Inicial { get; set; }
        public double Autonomia { get; set; }
        public double ReguaFinal { get; set; }
        public double ReguaInicial { get; set; }
    }

    public class ConsumptionReportRow
    {
        public string TagName { get; set; } = string.Empty; // BAA 901, etc.
        public string Description { get; set; } = string.Empty;
        public double ConsumoDiaMwh { get; set; }
        public double PotenciaMediaMw { get; set; }
        public double AcumuladoMesKwh { get; set; }
        public double AcumuladoMedidor { get; set; }
    }

    public class StandbyData
    {
        public string Label { get; set; } = "BAE 901 Energia ativa - Consumida Alimentador Concessionaria";
        public double LeituraFinal { get; set; }
        public double LeituraInicial { get; set; }
        public double ConsumoMwh { get; set; }
        public double PotenciaMediaMw { get; set; }
        public double AcumuladoMwhMes { get; set; }
    }

    public class LubricatingOilCarterRow
    {
        public int UgNumber { get; set; }
        public double VariacaoCarterCm { get; set; }
        public double ConsumoLitros { get; set; }
        public double RelacaoLitrosKw { get; set; }
        public double NivelReguaCm { get; set; }
        public double CompletadoLitrosMes { get; set; }
        public double SlocAcumulado { get; set; }
    }

    public class LubOilConsumptionData
    {
        public double ConsumoTotalM3 { get; set; }
        public double LeituraFinal { get; set; }
        public double LeituraInicial { get; set; }
    }

    public class SeparatorRow
    {
        public string Name { get; set; } = string.Empty;
        public double HorasDia { get; set; }
        public double HorasMes { get; set; }
        public double HorimetroTotal { get; set; }
    }

    public class LubricatingOilStockRow
    {
        public string Description { get; set; } = string.Empty;
        public double EstoqueFinalM3 { get; set; }
        public double EstoqueInicialM3 { get; set; }
    }

    public class FuelReceivingRow
    {
        public string TagName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public double LeituraFinal { get; set; }
        public double LeituraInicial { get; set; }
        public double Recebido { get; set; }
        public double AcumuladoMes { get; set; }
    }

    public class UgReportRow
    {
        public int UgNumber { get; set; }
        public string UgName => $"Unidade Geradora {UgNumber:D2}";
        
        // Geração kWh
        public double GeracaoDia { get; set; }
        public double PotenciaMedia { get; set; } // GeracaoDia / 24
        public double AcumuladoMesKwh { get; set; }
        
        // Partidas
        public int PartidasDia { get; set; }
        
        // Tempo de Operação
        public double TempOpDia { get; set; }
        public double AcumuladoMesHoras { get; set; }
        
        // Horímetro Total
        public double HorimetroTotal { get; set; }
        
        // Lavagem TC
        public double LavagemTC { get; set; }
        
        // Status e Indisponibilidade (para o RDO Corporativo/New RDO)
        public string Status { get; set; } = string.Empty;
        public string MotivoIndisponibilidade { get; set; } = string.Empty;
        public string PrevisaoRetorno { get; set; } = string.Empty;
    }
}
