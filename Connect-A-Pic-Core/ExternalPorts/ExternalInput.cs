
using System.Numerics;
using CAP_Core.LightCalculation.AbsolutePower;

namespace CAP_Core.ExternalPorts
{
    public class ExternalInput : ExternalPort
    {
        private LaserType _laserType;
        public LaserType LaserType
        {
            get => _laserType;
            set
            {
                _laserType = value;
                OnPropertyChanged();
            }
        }

        public Complex _inFlowPower;
        public Complex InFlowPower
        {
            get => _inFlowPower;
            set
            {
                _inFlowPower = value;
                OnPropertyChanged();
            }
        }
		public Complex InFlowField => Complex.FromPolarCoordinates(Math.Sqrt(InFlowPower.Magnitude), InFlowPower.Phase);

        /// <summary>
        /// Absolute power in mW that one normalized unit of <see cref="InFlowPower"/> stands for:
        /// the output power of the laser feeding this input. Only absolute-power results use it;
        /// the normalized simulation ignores it. Defaults to 1 mW (0 dBm).
        /// </summary>
        public double LaserOutputPowerMw { get; init; } = OpticalPower.DefaultLaserMilliwatts;
		public ExternalInput(string pinName, LaserType inputLaserType, int tilePositionY, Complex inflowPower, bool isLeftPort = true) : base(pinName, tilePositionY, isLeftPort)
		{
            LaserType = inputLaserType;
            InFlowPower = inflowPower;
		}
	}
}
