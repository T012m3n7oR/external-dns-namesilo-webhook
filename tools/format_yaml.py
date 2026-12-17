#!/usr/bin/env python3
"""Format YAML with block-style mappings and sequences, preserving comments.

Plain manifests use 2-space mapping indent. SOPS-encrypted secrets (`*.enc.yaml` /
`*.enc.yml`) use 4-space mapping indent to match `sops` rewrite output.
"""

from __future__ import annotations

import argparse
import io
import re
import sys
from pathlib import Path
from typing import Any

from ruamel.yaml import YAML
from ruamel.yaml.comments import CommentedMap, CommentedSeq

EXCLUDED_PARTS = {".git", "vendor-chart", "charts"}


def sops_path_patterns(root: Path) -> list[re.Pattern[str]]:
    config_root = root if root.is_dir() else root.parent
    config_path = config_root / ".sops.yaml"
    if not config_path.is_file():
        return []
    config = YAML(typ="safe").load(config_path.read_text()) or {}
    patterns = []
    for rule in config.get("creation_rules", []):
        expression = rule.get("path_regex")
        if expression:
            patterns.append(re.compile(expression))
    return patterns


def is_sops_managed(path: Path, root: Path, patterns: list[re.Pattern[str]]) -> bool:
    config_root = root if root.is_dir() else root.parent
    relative_path = path.relative_to(config_root).as_posix()
    return any(pattern.search(relative_path) for pattern in patterns)


def all_yaml_files(root: Path) -> list[Path]:
    if root.is_file():
        if root.suffix not in {".yaml", ".yml"} or EXCLUDED_PARTS.intersection(
            root.parts
        ):
            return []
        return [root]
    return sorted(
        path
        for suffix in ("*.yaml", "*.yml")
        for path in root.rglob(suffix)
        if not EXCLUDED_PARTS.intersection(path.parts)
    )


def yaml_files(root: Path) -> list[Path]:
    sops_patterns = sops_path_patterns(root)
    return [
        path
        for path in all_yaml_files(root)
        if not is_sops_managed(path, root, sops_patterns)
    ]


def is_sops_enc(path: Path) -> bool:
    return path.name.endswith((".enc.yaml", ".enc.yml"))


def block_style(value: Any) -> None:
    if isinstance(value, (CommentedMap, CommentedSeq)):
        value.fa.set_block_style()
        children = value.values() if isinstance(value, CommentedMap) else value
        for child in children:
            block_style(child)


def format_yaml(path: Path) -> str:
    source = path.read_text()
    yaml = YAML(typ="rt")
    yaml.preserve_quotes = True
    yaml.width = 4096
    # sops rewrites secrets with 4-space maps; keep CI aligned with that default.
    if is_sops_enc(path):
        yaml.indent(mapping=4, sequence=6, offset=4)
    else:
        yaml.indent(mapping=2, sequence=4, offset=2)
    yaml.explicit_start = source.lstrip().startswith("---")
    documents = list(yaml.load_all(source))
    for document in documents:
        block_style(document)

    output = io.StringIO()
    yaml.dump_all(documents, output)
    return "\n".join(line.rstrip() for line in output.getvalue().splitlines()) + "\n"


def check_sops_syntax(root: Path) -> int:
    failures = 0
    patterns = sops_path_patterns(root)
    files = [
        path for path in all_yaml_files(root) if is_sops_managed(path, root, patterns)
    ]
    for path in files:
        try:
            list(YAML(typ="safe").load_all(path.read_text()))
        except Exception as error:  # noqa: BLE001 - report every invalid file
            print(f"{path}: {error}", file=sys.stderr)
            failures += 1
    if failures:
        return 1
    print(f"Valid SOPS-managed YAML syntax ({len(files)} files)")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--write", action="store_true", help="write formatted files")
    parser.add_argument(
        "--check", action="store_true", help="fail when files need formatting"
    )
    parser.add_argument("root", nargs="?", type=Path, default=Path("."))
    args = parser.parse_args()
    if args.write and args.check:
        parser.error("--write and --check are mutually exclusive")

    failures = 0
    if args.check:
        # Ordinary YAML is parsed during formatting; SOPS files are syntax-checked
        # separately because their original encryption-oriented formatting is kept.
        failures += check_sops_syntax(args.root)

    for path in yaml_files(args.root):
        try:
            formatted = format_yaml(path)
        except Exception as error:  # noqa: BLE001 - report every invalid file
            print(f"{path}: {error}", file=sys.stderr)
            failures += 1
            continue
        if formatted == path.read_text():
            continue
        if args.write:
            path.write_text(formatted)
            print(f"formatted {path}")
        else:
            print(path)
            failures += 1

    return 1 if failures else 0


if __name__ == "__main__":
    raise SystemExit(main())
