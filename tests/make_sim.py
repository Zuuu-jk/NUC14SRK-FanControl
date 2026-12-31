"""Run the panel logic tests on Windows with the .NET 10 SDK, without fan I/O."""

import os
from pathlib import Path
import shutil
import subprocess
import tempfile


def prepare(source: Path, output: Path) -> None:
    for name in ('NUC14SRK-FanControl.csproj', 'NUC14SRK.ico', 'NuGet.Config', 'FanControl.cs',
                 'PanelWindow.cs', 'Drawing.cs', 'CurveDialog.cs'):
        shutil.copy(source / name, output / name)
    shutil.copy(Path(__file__).with_name('SimClient.cs'), output)
    for name in ('CurveProfile.cs', 'Program.cs'):
        code = (source / name).read_text('utf8').replace('Registry.', 'FakeRegistry.')
        code = code.replace('File.Exists(path)', 'FakeRegistry.LegacyExists(path)')
        (output / name).write_text(code, encoding='utf8')

    # Retain the production command and overlay mapping, substituting a recorder
    # for calls into ATKACPI, the power API and the temperature sensors.
    h = (source / 'Hardware.cs').read_text('utf8')
    h = h[:h.index('    [DllImport')] + """
    internal static (uint,uint,uint) request;
    internal static Guid sent;
    static uint PowerSetActiveOverlayScheme(Guid overlay) { sent=overlay;return 0; }
    static SafeFileHandle Open()=>new SafeFileHandle(IntPtr.Zero,false);
    static uint Call(SafeFileHandle device,uint method,uint id,uint value){request=(method,id,value);return 1;}
    internal static Metrics Read()=>default;

""" + h[h.index('    // DSTS'):h.index('    static int? CpuTemperature')] + '}\n'
    if any(x in h for x in ('DllImport', 'DeviceIoControl', 'CreateFile(')):
        raise RuntimeError('Mock hardware substitution failed')
    (output / 'Hardware.cs').write_text(h, encoding='utf8')


def main() -> None:
    here = Path(__file__).resolve().parent
    source = here.parent / 'nuc'
    if not source.is_dir():
        source = here / 'NUC-compact' / 'nuc'
    dotnet = os.environ.get('DOTNET_HOST_PATH') or 'dotnet'
    with tempfile.TemporaryDirectory(prefix='nuc-panel-test-') as tmp:
        output = Path(tmp)
        prepare(source, output)
        subprocess.run([dotnet, 'build', 'NUC14SRK-FanControl.csproj', '-c', 'Release',
                        '-p:OutputType=Exe', '-p:UseSharedCompilation=false',
                        '-p:StartupObject=NucFanControl.SimClient', '-v', 'quiet'],
                       cwd=output, check=True)
        dll = output / 'bin' / 'Release' / 'net10.0-windows' / 'NUC14SRK-FanControl.dll'
        subprocess.run([dotnet, str(dll)], cwd=output, check=True)


if __name__ == '__main__':
    main()
