"""Read setup geometry from the simulations built by the solver bridges (micrometres)."""

from contextlib import contextmanager
import importlib


def vector(value):
    if hasattr(value, "x"):
        return [float(value.x), float(value.y), float(value.z)]
    return [float(v) for v in value]


def plane(center, size, port, direction=(0, 0, 0)):
    return dict(center=vector(center), size=vector(size), port=port,
                direction=vector(direction))


def tidy3d_setup(modeler, wavelength):
    """sim_dict builds the actual shifted sources locally; never access batch/jobs."""
    sim = next(iter(modeler.sim_dict.values()))
    low, high = sim.simulation_bounds
    sources = []
    for source in sim.sources:
        axis = list(source.size).index(0)
        direction = [0, 0, 0]
        direction[axis] = 1 if source.direction == "+" else -1
        sources.append(plane(source.center, source.size, source.name, direction))
    return dict(cell_min=vector(low), cell_max=vector(high),
                pml=[list(map(float, pair)) for pair in sim.pml_thicknesses],
                sources=sources,
                monitors=[plane(m.center, m.size, m.name) for m in sim.monitors],
                wavelength=float(wavelength), is_3d=True)


class SetupComplete(Exception):
    """Unwinds gplugins immediately after construction, before plotting or stepping."""


@contextmanager
def capture_meep_setup(spec):
    """Observe gplugins' actual mode regions, including its source/monitor offsets."""
    import meep as mp
    module = importlib.import_module("gplugins.gmeep.write_sparameters_meep")
    original_build = module.get_simulation
    original_monitor = mp.Simulation.add_mode_monitor
    regions = {}

    def monitor(sim, *args, **kwargs):
        result = original_monitor(sim, *args, **kwargs)
        regions[id(result)] = args[-1]
        return result

    def build(*args, **kwargs):
        built = original_build(*args, **kwargs)
        if "_setup" not in spec and "_setup_error" not in spec:
            try:
                spec["_setup"] = meep_setup(built, regions, spec, mp)
            except Exception as error:
                if spec.get("mode") == "setup":
                    raise
                spec["_setup_error"] = str(error)
        if spec.get("mode") == "setup":
            raise SetupComplete()
        return built

    module.get_simulation = build
    mp.Simulation.add_mode_monitor = monitor
    try:
        yield
    finally:
        module.get_simulation = original_build
        mp.Simulation.add_mode_monitor = original_monitor


def meep_setup(built, regions, spec, mp):
    """Extract the first excitation in the component coordinate system."""
    sim = built["sim"]
    center, size = vector(sim.geometry_center), vector(sim.cell_size)
    pml = [[0.0, 0.0] for _ in range(3)]
    for layer in sim.boundary_layers:
        for axis, axis_name in enumerate((mp.X, mp.Y, mp.Z)):
            if size[axis] == 0 or layer.direction not in (mp.ALL, axis_name):
                continue
            for side, side_name in enumerate((mp.Low, mp.High)):
                if layer.side in (mp.ALL, side_name):
                    pml[axis][side] = float(layer.thickness)
    return dict(
        cell_min=[c - s / 2 for c, s in zip(center, size)],
        cell_max=[c + s / 2 for c, s in zip(center, size)], pml=pml,
        sources=[plane(s.center, s.size, built["port_source_name"], s.eig_kpoint)
                 for s in sim.sources],
        monitors=[plane(regions[id(m)].center, regions[id(m)].size, name)
                  for name, m in built["monitors"].items()],
        wavelength=(float(spec.get("wavelength_start", 1.5)) +
                    float(spec.get("wavelength_stop", 1.6))) / 2,
        is_3d=bool(spec.get("is_3d", False)))
