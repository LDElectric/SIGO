using System;

namespace SIGO.Core.Models
{
    // ============================================
    // ARMAZENAMENTO - Dados Calculados (Read-Only para usuário)
    // ============================================

    /// <summary>
    /// Produção de Energia (calculado a partir de MidnightReadings)
    /// </summary>
    public class EnergyProduction
    {
        public int Id { get; set; }
        public DateTime ProductionDate { get; set; }
        public int GeneratorId { get; set; }
        public string MeterCode { get; set; } = string.Empty;  // "BAO 901", "BAO 902", etc.

        // Valores calculados
        public decimal CurrentReading { get; set; }
        public decimal PreviousReading { get; set; }
        public decimal DailyGeneration { get; set; }  // (Current - Previous) / 1000

        public DateTime CalculatedAt { get; set; }
    }

    /// <summary>
    /// Horas de Operação (calculado)
    /// </summary>
    public class OperatingHours
    {
        public int Id { get; set; }
        public DateTime OperationDate { get; set; }
        public int MachineNumber { get; set; }  // 1-9
        public string MachineName { get; set; } = string.Empty;  // "Maq 1", etc.
        public decimal HoursOfOperation { get; set; }
        public DateTime CalculatedAt { get; set; }
    }

    /// <summary>
    /// Consumo Específico de Combustível - SFOC
    /// </summary>
    public class SpecificFuelConsumption
    {
        public int Id { get; set; }
        public DateTime CalculationDate { get; set; }
        public decimal TotalEnergyGenerated { get; set; }  // MWh
        public decimal TotalFuelConsumed { get; set; }  // Litros
        public decimal GrossSpecificConsumption { get; set; }  // g/kWh
        public decimal PlantSpecificConsumption { get; set; }
        public decimal SFOC { get; set; }
        public DateTime CalculatedAt { get; set; }
    }

    /// <summary>
    /// Controle Horário (calculado)
    /// </summary>
    public class HourlyControl
    {
        public int Id { get; set; }
        public DateTime ControlDate { get; set; }
        public int MotorNumber { get; set; }  // 1-9
        public int Hour { get; set; }  // 0-23
        public bool IsOperating { get; set; }
        public decimal? PowerOutput { get; set; }  // MW
        public decimal? FuelConsumption { get; set; }  // L/h
        public DateTime CalculatedAt { get; set; }
    }

    /// <summary>
    /// Lavagem de Turbina (calculado/agendado)
    /// </summary>
    public class TurbineWashing
    {
        public int Id { get; set; }
        public DateTime WashDate { get; set; }
        public int GeneratorId { get; set; }  // DG 01-09
        public string GeneratorName { get; set; } = string.Empty;
        public bool WasWashed { get; set; }
        public decimal? HoursSinceLastWash { get; set; }
        public string Observations { get; set; } = string.Empty;
        public DateTime CalculatedAt { get; set; }
    }

    /// <summary>
    /// HMR Componentes (Hours Meter Reading)
    /// </summary>
    public class ComponentHMR
    {
        public int Id { get; set; }
        public DateTime ReadingDate { get; set; }
        public string ComponentName { get; set; } = string.Empty;
        public int? GeneratorId { get; set; }
        public decimal HoursReading { get; set; }
        public decimal? HoursSinceLastMaintenance { get; set; }
        public DateTime CalculatedAt { get; set; }
    }

    /// <summary>
    /// Disponibilidade Diária Standard Power Unit
    /// </summary>
    public class DailyAvailability
    {
        public int Id { get; set; }
        public DateTime AvailabilityDate { get; set; }
        public decimal TotalAvailableHours { get; set; }
        public decimal TotalOperatingHours { get; set; }
        public decimal AvailabilityPercentage { get; set; }
        public decimal GenerationCapacity { get; set; }  // MW
        public string Observations { get; set; } = string.Empty;
        public DateTime CalculatedAt { get; set; }
    }

    /// <summary>
    /// Resumo de Energia Consolidado
    /// </summary>
    public class EnergyConsolidation
    {
        public int Id { get; set; }
        public DateTime ConsolidationDate { get; set; }
        public int UnitNumber { get; set; }  // UG#011, UG#021, etc.
        
        // Energia
        public decimal EnergyMeterReading { get; set; }
        public decimal FuelMeterReading { get; set; }
        public decimal EnergyGenerated { get; set; }
        public decimal FuelConsumed { get; set; }
        public decimal SpecificConsumption { get; set; }
        
        public DateTime CalculatedAt { get; set; }
    }
}
