using CAP_Core.ExternalPorts;
using CAP_Core.Grid;
using CAP_Core.Helpers;
using CAP_Core.LightCalculation.Validation;
using System.Collections.Concurrent;
using System.Numerics;
namespace CAP_Core.LightCalculation
{
    public interface ILightCalculator
    {
        public Task<Dictionary<Guid, Complex>> CalculateFieldPropagationAsync(CancellationTokenSource cancelToken, int LaserWaveLengthInNm);
    }

    public class GridLightCalculator : ILightCalculator
    {
        public readonly GridManager Grid;
        public SMatrix? SystemSMatrix { get; private set; }
        public ISystemMatrixBuilder SystemMatrixBuilder { get; }
        private readonly ISMatrixValidator? _validator;

        /// <summary>
        /// The most recent validation result from the last simulation run.
        /// Null if no validator is configured or no simulation has run yet.
        /// </summary>
        public SMatrixValidationResult? LastValidationResult { get; private set; }

        public GridLightCalculator(ISystemMatrixBuilder systemMatrixBuilder, GridManager grid, ISMatrixValidator? validator = null)
        {
            SystemMatrixBuilder = systemMatrixBuilder;
            Grid = grid;
            _validator = validator;
        }

        // calculates the light intensity and phase at a given PIN-ID for both light-flow-directions "in" and "out" for a given period of steps
        public async Task<Dictionary<Guid, Complex>> CalculateFieldPropagationAsync(CancellationTokenSource cancelToken, int LaserWaveLengthInNm)
        {
            SystemSMatrix = SystemMatrixBuilder.GetSystemSMatrix(LaserWaveLengthInNm);

            if (_validator != null)
            {
                LastValidationResult = _validator.Validate(SystemSMatrix);
            }

            var stepCount = SMatrix.DefaultMaxIterations;
            ConcurrentBag<UsedInput> usedInputs = Grid.ExternalPortManager.GetUsedExternalInputs()
                                 .Where(i => i.Input.LaserType.WaveLengthInNm == LaserWaveLengthInNm)
                                 .ToConcurrentBag();
            var inputVector = UsedInputConverter.ToVectorOfFields(usedInputs, SystemSMatrix);

            var requireConvergence = Grid.TileManager.GetAllComponents()
                .Any(component => DeclaredGainCollector.DeclaredFieldGain(component) != null);
            var fieldsAtPins = await SystemSMatrix.CalcFieldAtPinsAfterStepsAsync(inputVector, stepCount, cancelToken,
                requireConvergence: requireConvergence) ?? new Dictionary<Guid, Complex>();
            return fieldsAtPins;
        }
    }
}
