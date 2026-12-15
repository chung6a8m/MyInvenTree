"""Task 11 owning-task oracle. Isolated synthetic data; never canonical fixtures.

Observe actual pinned HTTP and independently compare domain DB state.
The four nonempty deletion scenarios are deliberately upstream-only.
"""
import ast
from contextlib import closing
from datetime import datetime, timezone
from hashlib import sha256
import importlib.util
import json
import os
from pathlib import Path
import re
import sqlite3
import subprocess
from urllib.parse import urlencode, urlsplit, parse_qsl

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("p2_capture", ROOT / "scripts/capture-p2-catalog.py")
p2 = importlib.util.module_from_spec(spec)
spec.loader.exec_module(p2)
CAT = "/api/part/category/"
TREE = CAT + "tree/"
FLAGS = ("00", "01", "10", "11")  # delete_child_categories, delete_parts
TEXTS = {"T11 synthetic", "T11 keywords", "T11 edited", "T11 queries", "T11 alternate",
         "T11 child", "T11 grand", "T11 empty", "T11 Child", "T11 lifecycle",
         "T11 root duplicate", "T11 missing name", "T11 null name", "T11 null description",
         "T11 null fields", "T11 blank fields", "T11 structural", "T11 denied",
         "T11 invalid parent", "T11 invalid icon", "T11 omit flags",
         "T11 blank name", "T11 renamed", "T11 unique", "P2 root", "P2 other",
         "P2 child", "P2 part", "P2 synthetic", "T11 " + "x" * 100,
         "Duplicate names cannot exist under the same parent", "Invalid choice",
         "This field is required.", "This field may not be blank.",
         "This field may not be null.", 'Invalid pk "2147483647" - object does not exist.',
         "You cannot make this part category structural because some parts are already assigned to it!",
         "ti:folder:outline", "T11 bad icon", "ti:not-a-real-icon:outline", "ti:folder:not-a-variant",
         "Select a valid choice. That choice is not one of the available choices.",
         "Ensure this field has no more than 100 characters.", "Not found.",
         "Invalid icon format: T11 bad icon, expected: pack:name:variant",
         "Invalid icon name: not-a-real-icon", "Invalid icon variant: not-a-variant"}
TEXTS |= {"T11 " + key + " " + name for key in FLAGS
          for name in ("outer", "victim", "child", "grand", "direct", "nested")}
QUERY_KEYS = {"parent", "cascade", "top_level", "depth", "name", "structural", "exclude_tree",
              "search", "ordering", "limit", "offset", "path_detail", "max_level", "expand_to",
              "tree_id", "level", "context"}
MUTATIONS = {"POST", "PATCH", "PUT", "DELETE"}

def check(ok, code):
    p2.require(ok, code)

def query(path, **params):
    check(set(params) <= QUERY_KEYS, "query-key")
    return path + ("?" + urlencode(params) if params else "")

def detail(pk):
    check(type(pk) is int and 0 < pk <= 9007199254740991, "category-id")
    return CAT + str(pk) + "/"

def read_state():
    path = Path(os.environ["INVENTREE_DB_NAME"]).resolve()
    check(path.parent == Path(os.environ["RUNNER_TEMP"]).resolve() and path.is_file(), "isolated-db")
    with closing(sqlite3.connect(path.as_uri() + "?mode=ro", uri=True, timeout=5)) as db:
        db.execute("BEGIN")
        cats = {r[0]: dict(zip(("name", "description", "parent_id", "structural", "default_keywords",
                                "icon", "default_location_id", "level", "pathstring"), r[1:]))
                for r in db.execute("SELECT id,name,description,parent_id,structural,default_keywords,icon,default_location_id,level,pathstring FROM part_partcategory ORDER BY id")}
        parts = {r[0]: {"name": r[1], "category_id": r[2]}
                 for r in db.execute("SELECT id,name,category_id FROM part_part ORDER BY id")}
        other = {}
        for key, table in p2.TABLES.items():
            if key == "parts":
                continue
            rows = db.execute("SELECT * FROM " + table + " ORDER BY id").fetchall()
            encoded = json.dumps(rows, ensure_ascii=True, separators=(",", ":"), allow_nan=False,
                                 default=lambda v: {"bytes_sha256": sha256(v).hexdigest()} if isinstance(v, bytes) else None)
            other[key] = {"count": len(rows), "sha256": sha256(encoded.encode()).hexdigest()}
    return {"categories": cats, "parts": parts, "other": other}

def state_digest(state):
    return sha256(json.dumps(state, sort_keys=True, ensure_ascii=True, allow_nan=False).encode()).hexdigest()

def changed_rows(before, after):
    return {pk: {"before": before.get(pk), "after": after.get(pk)}
            for pk in sorted(set(before) | set(after)) if before.get(pk) != after.get(pk)}

def verify_unchanged(before, after):
    check(before == after, "unexpected-domain-change")

def verify_create(before, after, pk, requested):
    check(pk not in before["categories"] and pk in after["categories"], "create-pk")
    check(set(after["categories"]) == set(before["categories"]) | {pk}, "create-category-set")
    check({k: v for k, v in after["categories"].items() if k != pk} == before["categories"], "create-unrelated-category")
    check(before["parts"] == after["parts"] and before["other"] == after["other"], "create-unrelated-domain")
    row = after["categories"][pk]
    for field, column in (("name", "name"), ("parent", "parent_id"), ("description", "description"),
                          ("default_keywords", "default_keywords"), ("structural", "structural")):
        if field in requested:
            check(row[column] == requested[field], "create-field-" + field)
    return row

def verify_update(before, after, pk, *, allowed_categories, expected):
    check(set(after["categories"]) == set(before["categories"]), "update-category-set")
    check(set(changed_rows(before["categories"], after["categories"])) <= set(allowed_categories), "update-unrelated-category")
    check(before["parts"] == after["parts"] and before["other"] == after["other"], "update-unrelated-domain")
    check(all(after["categories"][pk].get(k) == v for k, v in expected.items()), "update-field")

def verify_delete(before, after, ids, key):
    check(key in FLAGS, "delete-flag-combination")
    children, parts = key[0] == "1", key[1] == "1"
    removed_cats = {ids["victim"]} | ({ids["child"], ids["grand"]} if children else set())
    removed_parts = ({ids["direct"], ids["nested"]} if children else {ids["direct"]}) if parts else set()
    check(set(after["categories"]) == set(before["categories"]) - removed_cats, "delete-category-set")
    check(set(after["parts"]) == set(before["parts"]) - removed_parts, "delete-part-set")
    # Only the selected subtree can change, not other seeded trees or original P2 data.
    mutable = {ids["child"], ids["grand"]}
    for pk in after["categories"]:
        if pk not in mutable:
            check(after["categories"][pk] == before["categories"][pk], "delete-unrelated-category")
    if not children:
        child = after["categories"][ids["child"]]
        grand = after["categories"][ids["grand"]]
        outer = before["categories"][ids["outer"]]
        check(child["parent_id"] == ids["outer"] and grand["parent_id"] == ids["child"], "delete-reparent")
        check(child["pathstring"] == outer["pathstring"] + "/" + child["name"], "delete-child-path")
        check(grand["pathstring"] == child["pathstring"] + "/" + grand["name"], "delete-grand-path")
        check(child["level"] == outer["level"] + 1 and grand["level"] == child["level"] + 1, "delete-level")
    expected_parts = {pk: dict(row) for pk, row in before["parts"].items() if pk not in removed_parts}
    if not parts:
        expected_parts[ids["direct"]]["category_id"] = ids["outer"]
        if children:
            expected_parts[ids["nested"]]["category_id"] = ids["outer"]
    check(after["parts"] == expected_parts, "delete-part-reparent")
    check(before["other"] == after["other"], "delete-unrelated-domain")

def verify_empty_delete(before, after, pk):
    check(pk in before["categories"], "delete-empty-missing")
    check(after["categories"] == {k: v for k, v in before["categories"].items() if k != pk}, "delete-empty-category")
    check(before["parts"] == after["parts"] and before["other"] == after["other"], "delete-empty-domain")

# Exact upstream bug observations only; target contract is GET-equivalent HEAD.
# The pinned RolePermission.has_permission indexes rolemap[request.method],
# ACTION_MAP lacks HEAD, and superusers return before that lookup.
HEAD_DIVERGENCES = {"t11-readonly-detail-head": 200, "t11-restricted-detail-head": 403}

def expected_case_ids():
    list_cases = ("list-default list-roots list-all list-child list-descendants list-depth "
                  "list-global-depth list-exclude-tree list-structural list-exact-name list-search "
                  "list-count-order list-path-detail detail-path tree-default tree-roots tree-expand "
                  "tree-child tree-search tree-search-exclude list-missing-parent list-invalid-order").split()
    actor_cases = "collection-options detail-options detail-head tree related-select missing-detail".split()
    denied = "create patch delete".split()
    lifecycle = ("collection-slashless detail-slashless collection-head invalid-csrf duplicate-sibling "
                 "duplicate-root same-name-other-parent case-variant missing-name null-name blank-name "
                 "long-name null-description null-optional blank-optional invalid-parent structural-create "
                 "lifecycle-create lifecycle-detail lifecycle-edit lifecycle-move lifecycle-self-cycle "
                 "descendant-cycle structural-direct-part structural-descendant-only rename-ancestor "
                 "rename-descendant-path lifecycle-delete omitted-flags lifecycle-icon-set lifecycle-icon-null "
                 "lifecycle-icon-format lifecycle-icon-name lifecycle-icon-variant lifecycle-put").split()
    suffixes = set(list_cases) | set(lifecycle)
    suffixes |= {a + "-" + c for a in ("superuser", "readonly", "restricted", "anonymous", "revoked") for c in actor_cases}
    suffixes |= {a + "-" + c for a in ("readonly", "restricted", "anonymous", "revoked") for c in denied}
    suffixes |= {"nonempty-delete-" + key for key in FLAGS}
    return {"t11-" + suffix for suffix in suffixes}

def verify_candidate_set(output, hashes):
    expected = expected_case_ids()
    check(set(hashes) == expected, "case-set")
    check({p.name for p in output.iterdir()} == {cid + ".json" for cid in expected}, "candidate-set")
    for cid, digest in hashes.items():
        path = output / (cid + ".json")
        check(path.is_file() and not path.is_symlink(), "candidate-file")
        check(sha256(path.read_bytes()).hexdigest() == digest, "candidate-hash")

def source_literals(task8):
    source = ROOT / ".upstream/inventree"
    check(subprocess.check_output(["git", "-C", str(source), "rev-parse", "HEAD"], text=True).strip() == p2.PIN, "pinned-source")
    check(not subprocess.check_output(["git", "-C", str(source), "status", "--porcelain"], text=True).strip(), "dirty-source")
    # Only allow text actually present as static literals in pinned source.
    # Unknown/dynamic response text remains redacted, not silently accepted.
    for path in ("part/api.py", "part/models.py", "part/serializers.py",
                 "InvenTree/models.py", "InvenTree/api.py", "InvenTree/serializers.py", "common/icons.py"):
        tree = ast.parse((source / "src/backend/InvenTree" / path).read_text(encoding="utf-8"))
        for node in ast.walk(tree):
            if isinstance(node, ast.Constant) and isinstance(node.value, str):
                task8.known_text(node.value)
    task8.SAFE.update(TEXTS)
    permission_source = (source / "src/backend/InvenTree/InvenTree/permissions.py").read_text(encoding="utf-8")
    permission_tree = ast.parse(permission_source)
    action_map = next((node.value for node in permission_tree.body if isinstance(node, ast.Assign)
                       and any(isinstance(t, ast.Name) and t.id == "ACTION_MAP" for t in node.targets)), None)
    check(isinstance(action_map, ast.Dict) and "HEAD" not in [k.value for k in action_map.keys if isinstance(k, ast.Constant)]
          and "permission = rolemap[request.method]" in permission_source, "head-divergence-source")

def add_safe_paths(task8, state):
    for row in state["categories"].values():
        path = row["pathstring"]
        if isinstance(path, str) and all(segment in TEXTS for segment in path.split("/")):
            task8.SAFE.add(path)

def add_paging_links(task8, raw, route, base):
    if not isinstance(raw, dict):
        return
    requested = urlsplit(route)
    original = dict(parse_qsl(requested.query, keep_blank_values=True))
    for key in ("next", "previous"):
        value = raw.get(key)
        if value is None:
            continue
        check(isinstance(value, str), "paging-link-type")
        u = urlsplit(value)
        b = urlsplit(base)
        check((u.scheme, u.netloc, u.path) == (b.scheme, b.netloc, requested.path) and not u.fragment, "paging-origin")
        pairs = parse_qsl(u.query, keep_blank_values=True)
        check(len(pairs) == len(dict(pairs)), "paging-duplicate")
        check(all(k in QUERY_KEYS and ((k in ("limit", "offset") and v.isdecimal()) or original.get(k) == v)
                  for k, v in pairs), "paging-query")
        task8.SAFE.add(value)

def projection(task8, raw, route, base):
    add_paging_links(task8, raw, route, base)
    return task8.scrub(raw)

def run():
    task8 = p2.sanitizer()
    source_literals(task8)
    core = task8.load_core()
    ids = p2.read_json(Path(os.environ["RUNNER_TEMP"]) / "task11-ids.json")
    check(set(ids) == set(FLAGS) | {"query"}, "seed-bindings")
    q = ids["query"]
    all_ids = [v for group in ids.values() for v in group.values()]
    check(all(type(v) is int and 0 < v <= 9007199254740991 for v in all_ids), "seed-id")
    for key in FLAGS:
        check(set(ids[key]) == {"outer", "victim", "child", "grand", "direct", "nested"}, "seed-scenario")
    check(set(q) == {"outer", "other", "child", "grand", "empty"}, "seed-query")
    output = ROOT / ".upstream/task11-category-candidates"
    output.mkdir(parents=True, exist_ok=False, mode=0o700)
    actors = {a: core.client() for a in ("superuser", "editor", "readonly", "restricted", "anonymous", "revoked")}
    for actor in ("superuser", "editor", "readonly", "restricted"):
        task8.login(core, actors[actor], "p2-" + ("admin" if actor == "superuser" else actor))
    stale = core.client()
    task8.login(core, stale, "p2-admin")
    actors["revoked"].cookies.update(stale.cookies)
    logout, _ = core.exchange(stale, "DELETE", core.SESSION)
    check(logout.status_code == 401 and core.auth_state(logout, False), "logout")
    replay, _ = core.exchange(actors["revoked"], "GET", core.SESSION)
    check(replay.status_code == 401 and core.auth_state(replay, False), "revoked-session")
    hashes = {}
    failures = []
    def observe(cid, method, route, body=None, *, actor="superuser", expected=(200,), state=None, csrf="valid"):
        check(re.fullmatch(r"t11-[a-z0-9-]+", cid) and cid not in hashes, "case-id")
        before = read_state()
        add_safe_paths(task8, before)
        client = actors[actor]
        token = client.cookies.get("csrftoken")
        headers = {"X-CSRFToken": token} if token else {}
        if csrf == "invalid":
            headers["X-CSRFToken"] = "invalid"
        response = client.request(method, core.BASE + route, json=body, headers=headers,
                                  timeout=30, allow_redirects=False)
        after = read_state()
        add_safe_paths(task8, after)
        try:
            raw = response.json()
        except ValueError:
            raw = None
            kind = "non-json" if response.content else "empty"
            payload = task8.REDACTED if response.content else None
        else:
            kind = "json"
            payload = projection(task8, raw, route, core.BASE)
        allow = [v.strip() for v in response.headers.get("Allow", "").split(",") if v.strip()]
        check(set(allow) <= p2.METHODS, "allow-header")
        code = None
        try:
            check(response.status_code in expected, "unexpected-http-status")
            if method in MUTATIONS and actor not in ("anonymous", "revoked"):
                check("X-CSRFToken" in response.request.headers, "csrf-probe-missing")
            if state is None or response.status_code >= 400:
                verify_unchanged(before, after)
            else:
                state(before, after, raw)
        except p2.CaptureError as exc:
            code = p2.failure_code(exc)
            failures.append(cid)
        # Only scrubbed row deltas (not arbitrary raw database rows) leave the runner.
        deltas = {}
        for key in ("categories", "parts"):
            deltas[key] = [{"pk": pk, **task8.scrub(delta)}
                           for pk, delta in changed_rows(before[key], after[key]).items()]
        record = {
            "id": cid, "upstream_sha": p2.PIN, "head_sha": os.environ["GITHUB_SHA"],
            "source": "github-actions-" + os.environ["GITHUB_RUN_ID"],
            "captured_at": datetime.now(timezone.utc).isoformat(), "review_status": "Pending review",
            "request": {"actor": actor, "method": method, "path": route, "body": body,
                        "csrf_mode": csrf, "csrf_header_present": "X-CSRFToken" in response.request.headers},
            "response": {"status": response.status_code, "kind": kind, "body": payload,
                         "allow": allow, "content_type": task8.scrub(response.headers.get("Content-Type", "").split(";")[0]),
                         "redirect_present": "Location" in response.headers},
            "state": {"before_sha256": state_digest(before), "after_sha256": state_digest(after),
                      "row_deltas": deltas, "other_tables_unchanged": before["other"] == after["other"]},
            "check": code or "pass",
        }
        if cid in HEAD_DIVERGENCES:
            record["intentional_divergence"] = {"upstream_status": 500, "target_status": HEAD_DIVERGENCES[cid],
                "reason": "Pinned RolePermission has no HEAD entry; target applies GET authorization."}
        secrets = [core.PASSWORD, *[c.value for cl in (*actors.values(), stale) for c in cl.cookies]]
        path = output / (cid + ".json")
        with path.open("x", encoding="utf-8") as stream:
            stream.write(p2.safe_serialization(record, secrets))
        hashes[cid] = sha256(path.read_bytes()).hexdigest()
        print(cid + ": HTTP " + str(response.status_code) + "; " + (code or "pass"), flush=True)
        return response.status_code, raw

    # Exact selected table, related parent and tree queries from pinned React/source.
    for cid, route in (
        ("list-default", CAT),
        ("list-roots", query(CAT, top_level="true", ordering="name")),
        ("list-all", query(CAT, cascade="true", ordering="pathstring")),
        ("list-child", query(CAT, parent=q["outer"], cascade="false")),
        ("list-descendants", query(CAT, parent=q["outer"], cascade="true")),
        ("list-depth", query(CAT, parent=q["outer"], cascade="true", depth=1)),
        ("list-global-depth", query(CAT, cascade="true", depth=1)),
        ("list-exclude-tree", query(CAT, cascade="true", exclude_tree=q["child"])),
        ("list-structural", query(CAT, structural="false", cascade="true")),
        ("list-exact-name", query(CAT, name="T11 child", cascade="true")),
        ("list-search", query(CAT, search="T11", cascade="true", ordering="-name", limit=2, offset=2)),
        ("list-count-order", query(CAT, cascade="true", ordering="-part_count", limit=2)),
        ("list-path-detail", query(CAT, parent=q["outer"], path_detail="true")),
        ("detail-path", query(detail(q["grand"]), path_detail="true")),
        ("tree-default", TREE),
        ("tree-roots", query(TREE, ordering="level", max_level=0)),
        ("tree-expand", query(TREE, ordering="level", max_level=0, expand_to=q["grand"])),
        ("tree-child", query(TREE, ordering="level", parent=q["outer"], max_level=1)),
        ("tree-search", query(TREE, ordering="level", search="T11 grand")),
        ("tree-search-exclude", query(TREE, ordering="level", search="T11", exclude_tree=q["child"])),
        ("list-missing-parent", query(CAT, parent=2147483647)),
        ("list-invalid-order", query(CAT, ordering="unknown")),
    ):
        observe("t11-" + cid, "GET", route, expected=(400,) if cid == "list-missing-parent" else (200,))
    for actor in ("superuser", "readonly", "restricted", "anonymous", "revoked"):
        for cid, method, route in (
            ("collection-options", "OPTIONS", CAT), ("detail-options", "OPTIONS", query(detail(q["child"]), context="true")),
            ("detail-head", "HEAD", detail(q["child"])), ("tree", "GET", TREE),
            ("related-select", "GET", query(CAT, cascade="true", exclude_tree=q["child"], limit=2)),
            ("missing-detail", "GET", detail(2147483647)),
        ):
            if actor in ("superuser", "readonly"):
                statuses = (404,) if cid == "missing-detail" else (200,)
            elif actor == "restricted":
                statuses = (403, 404)
            else:
                statuses = (401, 403)
            case_id = "t11-" + actor + "-" + cid
            if case_id in HEAD_DIVERGENCES:
                statuses = (500,)
            observe(case_id, method, route, actor=actor, expected=statuses)
    observe("t11-collection-slashless", "GET", CAT.rstrip("/"), expected=(301, 302, 307, 308, 404))
    observe("t11-detail-slashless", "GET", detail(q["child"]).rstrip("/"), expected=(301, 302, 307, 308, 404))
    observe("t11-collection-head", "HEAD", CAT)
    for actor in ("readonly", "restricted", "anonymous", "revoked"):
        statuses = (403,) if actor in ("readonly", "restricted") else (401, 403)
        observe("t11-" + actor + "-create", "POST", CAT, {"name": "T11 denied"}, actor=actor, expected=statuses)
        observe("t11-" + actor + "-patch", "PATCH", detail(q["empty"]), {"name": "T11 denied"}, actor=actor, expected=statuses)
        observe("t11-" + actor + "-delete", "DELETE", detail(q["empty"]),
                {"delete_child_categories": False, "delete_parts": False}, actor=actor, expected=statuses)
    observe("t11-invalid-csrf", "PATCH", detail(q["empty"]), {"name": "T11 denied"}, expected=(403,), csrf="invalid")

    # Known validation failures and uncertain null/case results. Success must prove an isolated insert.
    def create(cid, body, expected=(201,), actor="superuser"):
        def state(b, a, raw):
            check(isinstance(raw, dict) and type(raw.get("pk")) is int, "create-pk-response")
            verify_create(b, a, raw["pk"], body)
        return observe("t11-" + cid, "POST", CAT, body, actor=actor, expected=expected, state=state)

    create("duplicate-sibling", {"name": "T11 child", "parent": q["outer"]}, (400,))
    create("duplicate-root", {"name": "T11 queries", "parent": None}, (400,))
    create("same-name-other-parent", {"name": "T11 child", "parent": q["other"]}, (201,))
    create("case-variant", {"name": "T11 Child", "parent": q["outer"]}, (201,))
    create("missing-name", {"description": "T11 synthetic"}, (400,))
    create("null-name", {"name": None}, (400,))
    create("blank-name", {"name": ""}, (400,))
    create("long-name", {"name": "T11 " + "x" * 100}, (400,))
    create("null-description", {"name": "T11 null description", "description": None}, (400,))
    create("null-optional", {"name": "T11 null fields", "parent": None, "default_keywords": None, "icon": None}, (201,))
    create("blank-optional", {"name": "T11 blank fields", "description": "", "default_keywords": "", "icon": ""}, (201,))
    create("invalid-parent", {"name": "T11 invalid parent", "parent": 2147483647}, (400,))
    create("structural-create", {"name": "T11 structural", "structural": True}, (201,))
    status, raw = create("lifecycle-create", {"name": "T11 lifecycle", "description": "T11 synthetic",
                          "parent": q["outer"], "default_keywords": "T11 keywords"}, actor="editor")
    check(status == 201 and isinstance(raw, dict) and type(raw.get("pk")) is int, "lifecycle-prerequisite")
    pk = raw["pk"]
    observe("t11-lifecycle-detail", "GET", query(detail(pk), path_detail="true"), actor="editor")
    observe("t11-lifecycle-edit", "PATCH", detail(pk), {"name": "T11 renamed", "description": "T11 edited",
            "structural": True}, actor="editor",
            state=lambda b, a, _: verify_update(b, a, pk, allowed_categories={pk},
                                                expected={"name": "T11 renamed", "description": "T11 edited", "structural": 1}))
    observe("t11-lifecycle-move", "PATCH", detail(pk), {"parent": q["other"]}, actor="editor",
            state=lambda b, a, _: verify_update(b, a, pk, allowed_categories={pk},
                                                expected={"parent_id": q["other"], "pathstring": "T11 alternate/T11 renamed"}))
    observe("t11-lifecycle-icon-set", "PATCH", detail(pk), {"icon": "ti:folder:outline"}, actor="editor",
            state=lambda b, a, _: verify_update(b, a, pk, allowed_categories={pk}, expected={"icon": "ti:folder:outline"}))
    observe("t11-lifecycle-icon-null", "PATCH", detail(pk), {"icon": None}, actor="editor",
            state=lambda b, a, _: verify_update(b, a, pk, allowed_categories={pk}, expected={"icon": None}))
    for cid, icon in (("format", "T11 bad icon"), ("name", "ti:not-a-real-icon:outline"), ("variant", "ti:folder:not-a-variant")):
        observe("t11-lifecycle-icon-" + cid, "PATCH", detail(pk), {"icon": icon}, actor="editor", expected=(400,))
    observe("t11-lifecycle-put", "PUT", detail(pk), {"name": "T11 renamed", "description": "T11 edited",
            "parent": q["other"], "structural": True, "default_keywords": "T11 keywords"}, actor="editor",
            state=lambda b, a, _: verify_update(b, a, pk, allowed_categories={pk},
                expected={"name": "T11 renamed", "description": "T11 edited", "parent_id": q["other"], "structural": 1}))
    observe("t11-lifecycle-self-cycle", "PATCH", detail(pk), {"parent": pk}, actor="editor", expected=(400,))
    observe("t11-descendant-cycle", "PATCH", detail(q["outer"]), {"parent": q["grand"]}, expected=(400,))
    observe("t11-structural-direct-part", "PATCH", detail(ids["00"]["victim"]), {"structural": True}, expected=(400,))
    observe("t11-structural-descendant-only", "PATCH", detail(ids["00"]["child"]), {"structural": True},
            state=lambda b, a, _: verify_update(b, a, ids["00"]["child"], allowed_categories={ids["00"]["child"]}, expected={"structural": 1}))
    observe("t11-rename-ancestor", "PATCH", detail(q["child"]), {"name": "T11 unique"},
            state=lambda b, a, _: verify_update(b, a, q["child"], allowed_categories={q["child"], q["grand"]},
                                                expected={"name": "T11 unique", "pathstring": "T11 queries/T11 unique"}))
    observe("t11-rename-descendant-path", "GET", query(detail(q["grand"]), path_detail="true"))
    check(read_state()["categories"][q["grand"]]["pathstring"] == "T11 queries/T11 unique/T11 grand", "rename-descendant-path")
    observe("t11-lifecycle-delete", "DELETE", detail(pk), {"delete_child_categories": "false", "delete_parts": "false"},
            actor="editor", expected=(204,), state=lambda b, a, _: verify_empty_delete(b, a, pk))
    observe("t11-omitted-flags", "DELETE", detail(q["empty"]), expected=(400,),
            state=lambda b, a, _: verify_empty_delete(b, a, q["empty"]))
    # Each destructive scenario is independent; no scenario deletes the original P2 seed.
    for key in FLAGS:
        current = ids[key]
        observe("t11-nonempty-delete-" + key, "DELETE", detail(current["victim"]),
                {"delete_child_categories": key[0] == "1", "delete_parts": key[1] == "1"},
                expected=(204,), state=lambda b, a, _, current=current, key=key: verify_delete(b, a, current, key))
    verify_candidate_set(output, hashes)
    check(not failures, "hypothesis-or-state-mismatch")
    (output.parent / "task11-category-digest.json").write_text(
        json.dumps({"upstream_sha": p2.PIN, "head_sha": os.environ["GITHUB_SHA"], "count": len(hashes),
                    "review_status": "Pending review", "sha256": hashes}, sort_keys=True, indent=2) + "\n", encoding="utf-8")
    print("Task 11 oracle recorded " + str(len(hashes)) + " candidates; owner-task review still required.", flush=True)

if __name__ == "__main__":
    try:
        run()
    except Exception as exc:
        print("Task 11 diagnostic: " + p2.failure_code(exc), flush=True)
        raise SystemExit("Task 11 capture incomplete; no raw payloads printed.")
