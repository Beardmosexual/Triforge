"""gde-mcp's own check, over the real protocol (half a minute, no window, no game):
    python check.py SERVER.exe CONFIG.json [EDITOR_PROJECT] [--build]
Makes the project "GdeCheck" under the server's root anew. EDITOR_PROJECT: a COPY of an editor project under the root, to try editor_export on.
--build: also compiles the mod."""
import json, os, shutil, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gde import Server, ToolError
from PIL import Image
sys.stdout.reconfigure(encoding="utf-8")
args = [a for a in sys.argv[1:] if not a.startswith("--")]
exe, config = args[:2]
root = json.loads("\n".join(l.split(" //")[0] if not '"' in l else l for l in open(config, encoding="utf-8").read().replace("{ //", "{\n//").split("\n") if not l.strip().startswith("//")))["root"]
bad = 0


def ok(what, good):
    global bad
    bad += not good
    print(("ok    " if good else "WRONG ") + what)


with Server(exe, "--config", config) as s:
    q = lambda t, **a: s(t, quiet=True, **a)

    def refused(what, t, **a):
        try: q(t, **a)
        except ToolError as e: ok(f"refused: {what} ({str(e).splitlines()[0][:80]})", True)
        else: ok("refused: " + what, False)

    ok("older protocol: " + s.hello["protocolVersion"], len(s.ask("tools/list")["tools"]) >= 27)
    home = os.path.join(root, "GdeCheck")
    if os.path.isfile(os.path.join(home, "gde.json")): shutil.rmtree(home)
    q("project_create", folder="GdeCheck", id="GdeCheck", title="Check", author="nobody", description="made by check.py")
    q("sprite_create", name="blob", width=24, height=24, ramps={"c": ["#201030", "#603050", "#A06060", "#E0B080"]}, tags=[dict(name="idle", frames=2, ms=200), dict(name="death", frames=1)])
    q("sprite_draw", name="blob", cels=[dict(tag="idle", ops=[dict(op="ball", cx=12, cy=14, rx=8, ry=8, ramp="c"), dict(op="outline")]), dict(frame=1, ops=[dict(op="ball", cx=12, cy=16, rx=9, ry=6, ramp="c"), dict(op="outline")]), dict(frame=2, ops=[dict(op="ball", cx=12, cy=20, rx=9, ry=2, ramp="c")])])

    # out and in again
    q("sprite_export", name="blob", **{"as": "png"}); q("sprite_export", name="blob", **{"as": "aseprite"}); q("sprite_export", name="blob", **{"as": "gif"})
    out = os.path.join(home, "Export")
    sheet = Image.open(os.path.join(out, "blob.png")).convert("RGBA")
    ok(f"PNG sheet {sheet.size}", sheet.size == (72, 24))
    ok("GIF has its 2 frames", Image.open(os.path.join(out, "blob_idle.gif")).n_frames == 2)
    q("sprite_import", name="again", path=os.path.join(out, "blob.aseprite")); q("sprite_export", name="again", **{"as": "png"})
    ok("aseprite out and in: the same pixels", Image.open(os.path.join(out, "again.png")).convert("RGBA").tobytes() == sheet.tobytes())
    q("sprite_import", name="frompng", path=os.path.join(out, "blob.png"), frameWidth=24, frameHeight=24, tags=[{"name": "idle", "from": 0, "to": 1, "ms": 200}]); q("sprite_export", name="frompng", **{"as": "png"})
    ok("PNG in and out: the same pixels", Image.open(os.path.join(out, "frompng.png")).convert("RGBA").tobytes() == sheet.tobytes())

    ok("game_map: the picture and who is there", "Soldier" in q("game_map", area="2C"))

    # what must not be
    refused("a name with a path", "sprite_create", name="../x", width=8, height=8)
    refused("a project outside the root", "project_create", folder="../../x", id="X", title="", author="", description="")
    refused("an editor project outside the root", "editor_export", creature="Blob", editorProject="../..", like="08")
    refused("a ramp that is not there", "sprite_draw", name="blob", cels=[dict(frame=0, ops=[dict(op="ball", cx=1, cy=1, rx=3, ramp="zz")])])
    refused("a file that is no picture", "sprite_import", name="z", path=os.path.abspath(__file__))
    refused("a creature with a wrong key", "creature_set", id="Q", data=dict(helth=3))
    refused("a tool that is not there", "nope")
    refused("an argument too many", "sprite_info", name="blob", b=1)

    # a creature, a shot, a place; then back
    q("effect_set", id="puff", data=dict(sprite="again", tag="idle", speed=2, life=40, damage=1, hits="link"))
    q("creature_set", id="Blob", data=dict(name="Blob", kind="enemy", sprite="blob", health=4, damage=2, phases=[dict(below=1, roam="chase", speed=0.5, moves=[dict(name="spit", steps=[dict(anim="idle", frames=30, shoot=dict(effect="puff"))])])]))
    q("place", creature="Blob", area="2C", x=5, y=5)
    ok("validate finds nothing wrong", "No errors" in q("validate"))
    ok("deleting a sprite in use says who used it", "creature Blob" in q("sprite_delete", name="blob"))
    q("project_undo")
    before = q("part_get", type="creature", id="Blob")
    q("creature_set", id="Blob", data=dict(health=9)); q("project_undo")
    ok("undo brings the creature back", q("part_get", type="creature", id="Blob") == before)
    if len(args) > 2:
        said = q("editor_export", creature="Blob", editorProject=args[2], like="08")
        ok("editor_export, read back by the editor's code: the same", "the same pictures and animations" in said)
        print("      " + said.splitlines()[0][:200])
    if "--build" in sys.argv: ok("mod_build", "Built" in q("mod_build"))

with Server(exe, "--config", config, modern=True) as s:
    ok("newer protocol: server/discover and a call", bool(s.ask("server/discover")) and "content" in s.ask("tools/call", {"name": "guide", "arguments": {}}))
print("all well" if not bad else f"{bad} WRONG")
sys.exit(bool(bad))
