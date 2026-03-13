using SIGO.Core.Services;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.Data.Providers
{
    /// <summary>
    /// Implementação concreta do provedor de configurações operacionais
    /// Busca os valores do banco de dados via OperationalSettingsRepository
    /// </summary>
    public class OperationalSettingsProvider : IOperationalSettingsProvider
    {
        private readonly OperationalSettingsRepository _repository;

        public OperationalSettingsProvider(DatabaseManager dbManager)
        {
            _repository = new OperationalSettingsRepository(dbManager);
        }

        public OperationalSettings GetSettings()
        {
            return new OperationalSettings
            {
                DensidadeLFOKgDm3 = _repository.GetDensidadeLFOKgDm3(),
                NivelMaxCarterCm = _repository.GetNivelMaxCarterCm(),
                NivelMinCarterCm = _repository.GetNivelMinCarterCm(),
                FatorCmParaLitrosLO = _repository.GetFatorCmParaLitrosLO(),
                PotenciaNominalGlobal = _repository.GetPotenciaNominalGlobal(),
                ConsumoIdealGlobal = _repository.GetConsumoIdealGlobal()
            };
        }
    }
}
