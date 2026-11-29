"""Build a Russian per-machine Windows Installer package from a self-contained win-x64 publish."""
import argparse
import hashlib
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
import uuid
import xml.etree.ElementTree as ET


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("publish", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--wix", type=Path, required=True, help="WiX 3 binary directory")
    parser.add_argument("--version", default="1.0.1")
    args = parser.parse_args()
    publish = args.publish.resolve()
    output = args.output.resolve()
    wix = args.wix.resolve()
    root = Path(__file__).resolve().parents[1]
    payload = sorted(p for p in publish.rglob("*") if p.is_file())
    required = {"CalcRN.App.exe", "CalcRN.App.dll", "coreclr.dll", "catalog.json", "LICENSE",
                "CalcRN.App.deps.json", "CalcRN.App.runtimeconfig.json"}
    if not required <= {p.name for p in payload if p.parent == publish}:
        raise ValueError("Incomplete self-contained publish")
    if (publish / "catalog.json").read_bytes() != (root / "src/CalcRN.App/catalog.json").read_bytes():
        raise ValueError("Published catalog differs from the product catalog")
    ns = uuid.UUID("3e0075a8-b32e-414b-92d6-de67125ea6ca")
    title = "Калькулятор расчета нагрузки на специалиста"
    element = ET.SubElement
    xml = ET.Element("Wix", xmlns="http://schemas.microsoft.com/wix/2006/wi")
    product = element(xml, "Product", Id="*", UpgradeCode=str(ns), Language="1049",
                      Codepage="1251", Name=title, Manufacturer="CalcRN", Version=args.version)
    element(product, "Package", InstallerVersion="500", Compressed="yes", InstallScope="perMachine",
            Platform="x64", SummaryCodepage="1251")
    element(product, "MajorUpgrade", DowngradeErrorMessage="Уже установлена более новая версия CalcRN.")
    element(product, "MediaTemplate", EmbedCab="yes")
    icon = root / "src/CalcRN.App/CalcRN.ico"
    element(product, "Icon", Id="CalcRN.ico", SourceFile=str(icon))
    element(product, "Property", Id="ARPPRODUCTICON", Value="CalcRN.ico")
    element(product, "Property", Id="WIXUI_INSTALLDIR", Value="INSTALLFOLDER")
    element(product, "UIRef", Id="WixUI_InstallDir")
    target = element(product, "Directory", Id="TARGETDIR", Name="SourceDir")
    element(target, "Directory", Id="DesktopFolder")
    programs = element(target, "Directory", Id="ProgramFiles64Folder")
    install = element(programs, "Directory", Id="INSTALLFOLDER", Name="CalcRN")
    feature = element(product, "Feature", Id="Application", Title="CalcRN", Level="1")
    directories = {Path("."): install}

    def identifier(prefix, path):
        return prefix + hashlib.sha256(path.as_posix().lower().encode()).hexdigest()[:32]

    # A per-machine MSI cannot upgrade the earlier per-user installation in place.
    legacy = element(product, "Property", Id="LEGACYUSERINSTALL")
    element(legacy, "RegistrySearch", Id="FindPilot", Root="HKCU", Key=r"Software\CalcRN\Installer",
            Name=identifier("C", Path("CalcRN.App.exe")), Type="raw", Win64="yes")
    condition = element(product, "Condition", Message="Закройте CalcRN и удалите версию 1.0.0 через панель управления. Затем запустите установщик ещё раз.")
    condition.text = "Installed OR NOT LEGACYUSERINSTALL"

    for path in payload:
        rel = path.relative_to(publish)
        if (rel.parts[0] != "licenses" and path.suffix.lower() not in {".dll", ".exe"}
                and rel.as_posix() not in required):
            raise ValueError(f"Unexpected file in publish: {rel}")
        for parent in reversed(rel.parents):
            if parent not in directories:
                directories[parent] = element(directories[parent.parent], "Directory",
                                              Id=identifier("D", parent), Name=parent.name)
        key = identifier("C", rel)
        component = element(directories[rel.parent], "Component", Id=key, Win64="yes",
                            Guid="*")
        file = element(component, "File", Id=identifier("F", rel), Source=str(path), KeyPath="yes")
        if rel == Path("CalcRN.App.exe"):
            element(file, "Shortcut", Id="DesktopLink", Directory="DesktopFolder",
                    Name="CalcRN", Description=title, Advertise="yes",
                    WorkingDirectory="INSTALLFOLDER", Icon="CalcRN.ico")
        element(feature, "ComponentRef", Id=key)

    output.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=output.parent) as tmp:
        work = Path(tmp)
        license_text = (publish / "LICENSE").read_text(encoding="utf8")
        escaped = license_text.replace("\\", r"\\").replace("{", r"\{").replace("}", r"\}")
        escaped = "".join(c if c.isascii() else r"\u%d?" % int.from_bytes(
            c.encode("utf-16-le"), "little", signed=True) for c in escaped)
        rtf = work / "license.rtf"
        rtf.write_text(r"{\rtf1\ansi " + escaped.replace("\n", "\\par\n") + "}", encoding="ascii")
        element(product, "WixVariable", Id="WixUILicenseRtf", Value=str(rtf))
        ET.ElementTree(xml).write(work / "setup.wxs", encoding="utf-8", xml_declaration=True)
        subprocess.run([wix / "candle.exe", "-nologo", "setup.wxs"], cwd=work, check=True)
        subprocess.run([wix / "light.exe", "-nologo", "-ext", "WixUIExtension", "-cultures:ru-ru",
                        "-spdb", "-out", "setup.msi", "setup.wixobj"], cwd=work, check=True)
        (work / "setup.msi").replace(output)
    print(output)


if __name__ == "__main__":
    main()
