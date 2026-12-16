#!/usr/bin/env python3
"""Dependency-free smoke checks for AmpAll IR JSON Schema contracts."""

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def load_schema(relative_path: str) -> dict:
    path = ROOT / relative_path
    with path.open("r", encoding="utf-8") as stream:
        schema = json.load(stream)
    assert schema.get("$schema") == "https://json-schema.org/draft/2020-12/schema", path
    assert schema.get("type") == "object", path
    assert schema.get("additionalProperties") is False, path
    return schema


library = load_schema("schemas/ir-library-v1.schema.json")
association = load_schema("schemas/preset-ir-association-v1.schema.json")

assert library["properties"]["schemaVersion"]["const"] == 1
assert association["properties"]["schemaVersion"]["const"] == 1

library_required = set(library["required"])
assert {"schemaVersion", "libraryId", "entries"} <= library_required
assert library["properties"]["entries"]["maxItems"] == 10_000
assert library["$defs"]["irEntry"]["properties"]["frames"]["maximum"] == 1_048_576

association_required = set(association["required"])
assert {
    "schemaVersion",
    "associationId",
    "presetId",
    "irLibraryId",
    "irId",
    "irSha256",
    "enabled",
} <= association_required
assert association["properties"]["irSha256"]["pattern"] == "^[A-Fa-f0-9]{64}$"
assert association["properties"]["enabled"]["type"] == "boolean"
assert "relativePath" not in association["properties"]
assert "filePath" not in association["properties"]

print("PASS IR library schema parses and retains bounded v1 contract")
print("PASS preset-to-IR association schema parses and uses ID/hash references only")
