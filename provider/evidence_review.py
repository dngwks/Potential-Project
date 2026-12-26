"""Local artifact integrity and scope review. Never issues production evidence."""
from pathlib import Path
import hashlib, re
def inspect_artifact(root, record, expected_scope):
    if not isinstance(record, dict) or record.get("scope") != expected_scope:
        return "scope_mismatch"
    digest=record.get("sha256")
    if not isinstance(digest, str) or not re.fullmatch(r"[0-9a-fA-F]{64}", digest):
        return "hash_invalid"
    artifact=record.get("artifact")
    if not isinstance(artifact, str) or not artifact:
        return "missing_or_invalid"
    try:
        path=Path(artifact)
        if path.is_absolute():
            return "outside_root"
        root=Path(root).resolve(strict=True)
        path=(root/path).resolve(strict=True)
        if not path.is_relative_to(root) or not path.is_file():
            return "outside_root"
        with path.open("rb") as f:
            actual=hashlib.file_digest(f, "sha256").hexdigest()
        if actual.lower() != digest.lower():
            return "hash_mismatch"
    except (OSError, TypeError, KeyError, ValueError):
        return "missing_or_invalid"
    return "artifact_integrity_only"
def review_references(root, records, expected_scope):
    seen=set()
    results=[]
    for r in records:
        status=inspect_artifact(root, r, expected_scope)
        if status == "artifact_integrity_only":
            identity=(r["artifact"], r["sha256"].lower())
            if identity in seen:
                status="duplicate_reference"
            else:
                seen.add(identity)
        results.append(status)
    return dict(schema="potentialproject.provider.evidence_review/1", usage="diagnostic_only",
                source_status="source_unverified", settlement_allowed=False, checks=results)
