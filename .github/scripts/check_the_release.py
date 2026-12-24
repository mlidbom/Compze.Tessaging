"""Check the release before publish.yml sends any package to the shared feed.

Usage:
  python3 check_the_release.py <folder of every package, packed> <release folder to create>

A release publishes every package at the one version in CompzeVersion.props: every project under src that is packable. Each
must have release notes for the version, with no Unreleased section left, and require the repository's other packages at exactly
that version. Directory.Build.targets relies on undocumented NuGet behavior for those exact versions, so check the packed
dependencies here. A version that a release has tagged is refused, for one package or for all.

Any refusal is an error, and creates no release folder.

The release folder gets
- packages/: the packages to publish, as the shared feed takes them;
- symbols-and-notes/: their symbol packages; notes/<package>.md, the release notes of each; and release.json, which gives
  for each package the tag, title, files and notes of its GitHub release, their paths relative to a folder that holds
  both packages/ and symbols-and-notes/ merged, as publish.yml downloads them.
"""
import json
import pathlib
import re
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ElementTree
import zipfile

REPOSITORY = pathlib.Path(__file__).resolve().parents[2]


def local_name(element: ElementTree.Element) -> str:
    return element.tag.rsplit("}", 1)[-1]


class Package:
    """A packed package and its release notes."""

    def __init__(self, file: pathlib.Path) -> None:
        self.file = file
        self.symbols_file = file.with_suffix(".snupkg")
        with zipfile.ZipFile(file) as archive:
            nuspec_name = next(it for it in archive.namelist() if it.endswith(".nuspec") and "/" not in it)
            nuspec = ElementTree.fromstring(archive.read(nuspec_name))
        metadata = next(it for it in nuspec if local_name(it) == "metadata")
        self.id = next(it.text or "" for it in metadata if local_name(it) == "id")
        self.version = next(it.text or "" for it in metadata if local_name(it) == "version")
        self.dependencies = {it.get("id", ""): it.get("version", "") for it in metadata.iter() if local_name(it) == "dependency"}
        self.tag = f"{self.id}/v{self.version}"

    def check_dependencies(self, packages: dict[str, "Package"]) -> None:
        """Every release publishes all the packages together, so each requires the others exactly as built with it."""
        for dependency, version in self.dependencies.items():
            if dependency in packages and version != f"[{self.version}]":
                sys.exit(f"{self.id} must require {dependency} at exactly [{self.version}]. It requires {version}.")

    def release_notes(self) -> str:
        path = pathlib.Path("src") / self.id / "CHANGELOG.md"
        changelog = (REPOSITORY / path).read_text(encoding="utf-8-sig")
        if re.search(r"^##[ \t]+Unreleased[ \t]*$", changelog, re.MULTILINE | re.IGNORECASE):
            sys.exit(f"{path} still has a '## Unreleased' section. Run C-Prepare-Release before releasing.")
        sections = re.findall(rf"^##[ \t]+{re.escape(self.version)}[ \t]*\n(.*?)(?=^##[ \t]|\Z)", changelog, re.MULTILINE | re.DOTALL)
        if len(sections) != 1 or not sections[0].strip():
            sys.exit(f"{path} needs one '## {self.version}' section with release notes.")
        return sections[0].strip()


def released_tags() -> set[str]:
    listing = subprocess.run(["git", "-C", str(REPOSITORY), "ls-remote", "--tags", "origin"], check=True, capture_output=True, text=True).stdout
    return {line.split("\t")[1].removeprefix("refs/tags/").removesuffix("^{}") for line in listing.splitlines()}


def release_version() -> str:
    version = ElementTree.parse(REPOSITORY / "CompzeVersion.props").findtext("PropertyGroup/Version")
    if not version:
        sys.exit("CompzeVersion.props sets no <Version>.")
    return version


def package_ids() -> set[str]:
    return {it.stem for it in (REPOSITORY / "src").glob("*/*.csproj")
            if (ElementTree.parse(it).findtext("PropertyGroup/IsPackable") or "").strip().lower() != "false"}


def checked_packages(packed_folder: pathlib.Path) -> list[Package]:
    expected = package_ids()
    packages = [Package(file) for file in sorted(packed_folder.glob("*.nupkg"))]
    packed = {it.id: it for it in packages}
    if len(packages) != len(expected) or packed.keys() != expected:
        sys.exit(f"Expected one package for each packable project in src: {', '.join(sorted(expected))}. "
                 f"Found {len(packages)}: {', '.join(it.id for it in packages)}.")

    version = release_version()
    mismatches = [f"{it.id} {it.version}" for it in packages if it.version != version]
    if mismatches:
        sys.exit(f"Each package must be at the version in CompzeVersion.props, {version}. Different versions: {', '.join(mismatches)}.")

    for package in packages:
        if not package.symbols_file.is_file():
            sys.exit(f"Missing symbol package {package.symbols_file.name}.")
        package.check_dependencies(packed)

    tags = released_tags()
    existing = [it.tag for it in packages if it.tag in tags]
    if existing:
        sys.exit(f"A release has tagged {version} already: {', '.join(existing)}. Run C-Prepare-Release, which raises the version.")
    return packages


def create_the_release(packages: list[Package], release_notes: dict[str, str], release_folder: pathlib.Path) -> None:
    packages_folder = release_folder / "packages"
    symbols_and_notes_folder = release_folder / "symbols-and-notes"
    (symbols_and_notes_folder / "notes").mkdir(parents=True)
    packages_folder.mkdir()
    github_releases = []
    for package in packages:
        shutil.copy2(package.file, packages_folder)
        shutil.copy2(package.symbols_file, symbols_and_notes_folder)
        notes = f"notes/{package.id}.md"
        (symbols_and_notes_folder / notes).write_text(f"{release_notes[package.id]}\n", encoding="utf-8")
        github_releases.append({
            "tag": package.tag,
            "title": f"{package.id} {package.version}",
            "prerelease": "-" in package.version,
            "files": [package.file.name, package.symbols_file.name],
            "notes": notes,
        })
    (symbols_and_notes_folder / "release.json").write_text(json.dumps(github_releases, indent=2) + "\n", encoding="utf-8")


def check_and_create_the_release(packed_folder: pathlib.Path, release_folder: pathlib.Path) -> None:
    packages = checked_packages(packed_folder)
    notes = {it.id: it.release_notes() for it in packages}
    create_the_release(packages, notes, release_folder)
    for package in packages:
        print(f"{package.id} {package.version}: ready to publish")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    check_and_create_the_release(pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]))
