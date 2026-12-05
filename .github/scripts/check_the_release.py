"""Checks a packed release of the DbPool family before publish.yml publishes it, and writes its release notes.

Usage: python3 check_the_release.py <folder of the packed packages> <version> <release notes file to write>

- One package for each sproj under src/, each at the version, and nothing else.
- Each package depends on the others of the family at exactly the version, [version]: they use each other's internals.
  Directory.Build.targets brackets those versions through NuGet behavior that isn't documented, so this stops a release
  whose packages would accept another version of the family.
- CHANGELOG.md has a section for the version, "## [version] - date", which becomes the release notes.
"""
import pathlib
import re
import sys
import xml.etree.ElementTree as ElementTree
import zipfile

REPOSITORY = pathlib.Path(__file__).resolve().parents[2]


def nuspec_of(package: pathlib.Path) -> ElementTree.Element:
    with zipfile.ZipFile(package) as archive:
        name = next(it for it in archive.namelist() if it.endswith(".nuspec") and "/" not in it)
        return ElementTree.fromstring(archive.read(name))


def local_name(element: ElementTree.Element) -> str:
    return element.tag.rsplit("}", 1)[-1]


def problems_with_the_packages(folder: pathlib.Path, version: str) -> list[str]:
    family = sorted(it.name for it in (REPOSITORY / "src").iterdir() if (it / f"{it.name}.csproj").exists())
    packed: dict[str, ElementTree.Element] = {}
    problems: list[str] = []
    for package in sorted(folder.glob("*.nupkg")):
        nuspec = nuspec_of(package)
        metadata = next(it for it in nuspec if local_name(it) == "metadata")
        package_id = next(it.text for it in metadata if local_name(it) == "id")
        package_version = next(it.text for it in metadata if local_name(it) == "version")
        packed[package_id] = metadata
        if package_version != version:
            problems.append(f"{package.name} is version {package_version}, not {version}.")
        for dependency in metadata.iter():
            if local_name(dependency) == "dependency" and dependency.get("id") in family and dependency.get("version") != f"[{version}]":
                problems.append(f"{package_id} depends on {dependency.get('id')} {dependency.get('version')}, not exactly [{version}].")
    if sorted(packed) != family:
        problems.append(f"Packed {sorted(packed)}; the family is {family}.")
    return problems


def release_notes(version: str) -> str:
    changelog = (REPOSITORY / "CHANGELOG.md").read_text(encoding="utf-8")
    section = re.search(rf"^## \[{re.escape(version)}\][^\n]*\n(?P<notes>.*?)(?=^## |\Z)", changelog, re.MULTILINE | re.DOTALL)
    if section is None or not section["notes"].strip():
        sys.exit(f"CHANGELOG.md has no section for {version}: '## [{version}] - <date>', with what changed under it.")
    return section["notes"].strip() + "\n"


def main(folder: pathlib.Path, version: str, notes_file: pathlib.Path) -> None:
    problems = problems_with_the_packages(folder, version)
    if problems:
        sys.exit("\n".join(problems))
    notes_file.write_text(release_notes(version), encoding="utf-8")
    print(f"{len(list(folder.glob('*.nupkg')))} packages at {version}, the family's dependencies on each other exact.")


if __name__ == "__main__":
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    main(pathlib.Path(sys.argv[1]), sys.argv[2], pathlib.Path(sys.argv[3]))
