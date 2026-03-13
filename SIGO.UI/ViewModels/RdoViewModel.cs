using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SIGO.Core.Models.Dtos;

namespace SIGO.UI.ViewModels
{
    public class RdoViewModel : BaseViewModel
    {
        private RdoDto _currentRdo = new RdoDto();

        public RdoDto CurrentRdo
        {
            get => _currentRdo;
            set => SetProperty(ref _currentRdo, value);
        }

        public RdoViewModel()
        {
            LoadMockDataAsync().ConfigureAwait(false);
        }

        public async Task LoadMockDataAsync()
        {
            await ExecuteAsync(
                async () =>
                {
                    // Simular carregamento de dados
                    await Task.Delay(500);

                    CurrentRdo = new RdoDto
                    {
                        // 1. ENERGIA
                        Ug01Geracao = "143.5",
                        Ug01PotMedia = "8.2",
                        Ug01AcumMes = "1450.2",
                        Ug01Partidas = "1",
                        Ug01TempoOp = "24.0",
                        Ug01TempoOpAcum = "240.0",
                        Ug01Horimetro = "12345.6",
                        Ug01Lavagem = "-",

                        Ug02Geracao = "140.1",
                        Ug02PotMedia = "8.0",
                        Ug02AcumMes = "1400.5",
                        Ug02Partidas = "0",
                        Ug02TempoOp = "24.0",
                        Ug02TempoOpAcum = "240.0",
                        Ug02Horimetro = "12300.0",
                        Ug02Lavagem = "-",

                        TotalGeracao = "283.6",
                        TotalPotMedia = "16.2",
                        TotalAcumMes = "2850.7",
                        
                        // 1.2
                        TotalGeracaoLiq = "275.0",
                        TotalPotLiqMedia = "15.8",
                        TotalAcumMesLiq = "2760.0",

                        // 2. COMBUSTÍVEIS
                        Ug01CombWois = "2500",
                        Ug01CombSfoc = "0.200",
                        Ug01CombMedidor = "100000",
                        
                        Ug02CombWois = "2450",
                        Ug02CombSfoc = "0.205",
                        Ug02CombMedidor = "95000",

                        TotalCombWois = "4950",
                        TotalCombMedidor = "195000",

                        // 2.3 ESTOQUE
                        HfoTq1Lastro = "50",
                        HfoTq1Vol = "3000",
                        HfoTq1WoisFinal = "500",
                        HfoTq1WoisInicial = "510",
                        HfoTq1Autonomia = "5 dias",
                        HfoTq1Regua = "2.5m",
                        
                        // 3. ÓLEO
                        Ug01CarterNivel = "18.0",
                        Ug02CarterNivel = "17.5",
                        
                        // 4. OUTRAS
                        OsmoseFinal = "100",
                        OsmoseInicial = "90",
                        OsmoseConsumo = "10",
                        
                        SegDiasAmb = "365",
                        SegAcidSem = "0",
                        SegDiasCom = "365",
                        SegAcidCom = "0"
                    };
                },
                "Carregando dados RDO...",
                showProgress: false);
        }
        public void LoadMockData()
        {
            // Método síncrono para compatibilidade com código legado
            LoadMockDataAsync().ConfigureAwait(false);
        }
    }
}
