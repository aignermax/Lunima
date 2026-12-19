# Debian's MPI Meep build lacks MPB (no eigenmode sources), so the 3D reference uses the
# conda-forge MPI build of the same Meep release the 2D reference pinned. The conda-forge
# 1.25.0 package reports its module version as "1.25.0-beta".
FROM mambaorg/micromamba:1.5.8
RUN micromamba install -y -n base -c conda-forge python=3.11.18 \
    "pymeep=1.25.0=mpi_mpich_py311h1234567_1" "mpb=1.11.1=mpi_mpich_hb322358_4" \
    mpich=4.0.3 matplotlib && micromamba clean -a -y
ENV OMP_NUM_THREADS=1 OPENBLAS_NUM_THREADS=1 MPLBACKEND=Agg PATH=/opt/conda/bin:$PATH
WORKDIR /repo
