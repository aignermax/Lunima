namespace CAP.Avalonia.ViewModels.Process.CutAway.Editing;

/// <summary>The process-wide values of the process editor; null means the PDK does not declare it.</summary>
public interface IProcessLevelValues
{
    /// <summary>Core thickness, nm.</summary>
    double? CoreThicknessNm { get; set; }

    /// <summary>Minimum edge-to-edge waveguide gap, µm.</summary>
    double? MinWaveguideSpacingUm { get; set; }

    /// <summary>1-sigma core width deviation, nm.</summary>
    double? WidthToleranceNm { get; set; }

    /// <summary>1-sigma core thickness deviation, nm.</summary>
    double? ThicknessToleranceNm { get; set; }
}
