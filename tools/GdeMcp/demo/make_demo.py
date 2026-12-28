"""Makes the demo mod "Haunted Pantry" from nothing, all of it through the MCP server:
    python make_demo.py SERVER.exe CONFIG.json [FOLDER] [--build]"""
import os, sys
sys.path[:0] = [os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "client")]
from gde import Server, ToolError
import kettlecrab, slimothy, armoiregeddon, effects

EFFECTS = {
    "steam": dict(sprite="fx_steam", tag="fly", speed=2.1, slow=0.012, life=46, damage=1, hits="link", body=[14, 14], end="steam_end", blockable=True),
    "steam_end": dict(sprite="fx_steam", tag="end"),
    "wave": dict(sprite="fx_wave", speed=1.9, life=52, damage=2, hits="link", body=[16, 10], walls="stop", end="puff"),
    "puff": dict(sprite="fx_puff"),
    "hanger": dict(sprite="fx_hanger", speed=2.6, life=110, damage=2, hits="link", path="boomerang", walls="pass", pierces=True, body=[16, 16], sound="Boomerang"),
    "splinters": dict(sprite="fx_splinters"),
    "moth": dict(sprite="fx_moth", speed=1.0, life=260, damage=1, hits="link", path="homing", turn=1.6, walls="pass", body=[12, 10], end="puff", blockable=True),
    "static": dict(sprite="fx_static", speed=2.8, life=80, damage=6, hits="enemies", weapon="Ether", path="homing", turn=2.2, body=[20, 20], trail="spark", trailEvery=4, end="zap", light=dict(color="#6FB4FF", radius=44, flicker=0.4)),
    "zap": dict(sprite="fx_zap", light=dict(color="#A8E4FF", radius=70, flicker=0.6), sound="Shatter"),
    "spark": dict(sprite="fx_spark", adds=True),
}

SPELLS = {"static_cling": dict(name="STATIC CLING", icon="icon_static", magic=10, cooldown=26, given="talk", sound="IceRod", effect="spark", shoot=dict(effect="static", aim=False))}

CREATURES = {
    "Kettlecrab": dict(
        name="Kettlecrab", kind="enemy", sprite="kettlecrab", health=8, damage=1, faces="right", body=[30, 26], hurtSound="Tink",
        phases=[dict(below=1, roam="keep", speed=0.55, gap=[50, 100], moves=[
            dict(name="steam", weight=3, min=30, max=150, steps=[
                dict(anim="boil", frames=42, move="stand", sound="PoofIn"),
                dict(anim="spit", at=4, move="away", speed=0.4, sound="FireRod", shoot=dict(effect="steam", count=3, spread=34, **{"from": [23, -34]})),
                dict(anim="idle", frames=44, move="stand")]),
            dict(name="snip", weight=4, max=52, steps=[
                dict(anim="snip", frames=16, move="toward", speed=0.2),
                dict(anim="snip", frames=16, move="charge", speed=2.4, sound="Clank"),
                dict(anim="hurt", frames=36, move="stand")])])]),
    "Slimothy": dict(
        name="Postmaster Slimothy", kind="npc", sprite="slimothy", faces="right", body=[36, 26],
        phases=[dict(roam="wander", speed=0.18)],
        talk=[
            dict(when="flag:paid", text=["Nothing else for you today."]),
            dict(when="beaten:Armoiregeddon", text=["You beat the wardrobe? With the coats still in it?", "Then this is yours. Delivery was attempted 104 years ago. Nobody was born."], gives=dict(rupees=50, text="You got 50 rupees and a very old apology."), flag="paid"),
            dict(when="first", text=["Halt! Royal Express Mail. Slimothy, Postmaster. Fastest snail in the service.", "Second fastest. Gary passed me in the spring. We do not talk about Gary.", "I have a parcel for whoever fights the wardrobe down the road."],
                 ask="Is that you?", answers=["It is me", "What wardrobe?"], replies=["Sign here. And here. And lick this. Thank you.", "Big. Teeth. Hums at night. You will know. Take the parcel."],
                 gives=dict(spell="static_cling", text="You got STATIC CLING! It is one sock. It is furious.")),
            dict(when="again", pick="random", text=["The sock goes on Y. Do not put it on your foot. The last hero did.", "Neither rain nor snow. Salt, however, is a problem.", "Your letter is on its way. It left before the castle was built.", "If Gary asks, I was here first."])]),
    "Armoiregeddon": dict(
        name="ARMOIREGEDDON", kind="boss", sprite="armoiregeddon", health=70, damage=2, faces="none", body=[62, 74], knockback=False, wake=88, once=True, heartContainer=False, hurtSound="HammerPeg",
        intro=[dict(anim="hurt", frames=20, move="stand", sound="HeavyPush"), dict(anim="roar", frames=70, move="stand", shake=True, sound="Thud")],
        phases=[
            dict(below=1, roam="chase", speed=0.35, gap=[40, 80], moves=[
                dict(name="slam", weight=3, steps=[
                    dict(anim="crouch", frames=34, move="stand", sound="HeavyPush"),
                    dict(anim="leap", frames=34, move="charge", speed=1.7, hop=46, sound="Lift"),
                    dict(anim="land", frames=22, move="stand", shake=True, sound="HammerPound", effect="puff", shoot=dict(effect="wave", count=8, spread=360, **{"from": [0, -4]})),
                    dict(anim="idle", frames=50, move="stand")]),
                dict(name="hangers", weight=3, min=30, steps=[
                    dict(anim="fling", at=26, move="stand", shoot=dict(effect="hanger", count=2, spread=70, **{"from": [0, -46]})),
                    dict(anim="idle", frames=70, move="stand")])]),
            dict(below=0.5, roam="chase", speed=0.55, gap=[24, 50], tint="#FFC8D8",
                 enter=[dict(anim="roar", frames=90, move="stand", shake=True, guard=True, sound="Explosion")], moves=[
                dict(name="moths", weight=3, steps=[
                    dict(anim="roar", frames=90, at=16, move="stand", sound="Flute", shoot=dict(effect="moth", every=22, spread=0, turn=50, angle=-75, **{"from": [0, -44]})),
                    dict(anim="idle", frames=70, move="stand")]),
                dict(name="double_slam", weight=3, steps=[
                    dict(anim="crouch", frames=26, move="stand", sound="HeavyPush"),
                    dict(anim="leap", frames=30, move="charge", speed=2, hop=44, sound="Lift"),
                    dict(anim="land", frames=16, move="stand", shake=True, sound="HammerPound", effect="puff", shoot=dict(effect="wave", count=8, spread=360, **{"from": [0, -4]})),
                    dict(anim="leap", frames=34, move="charge", speed=2, hop=54, sound="Lift"),
                    dict(anim="land", frames=22, move="stand", shake=True, sound="HammerPound", effect="puff", shoot=dict(effect="wave", count=10, spread=360, angle=18, **{"from": [0, -4]})),
                    dict(anim="hurt", frames=66, move="stand")]),
                dict(name="wardrobe_malfunction", weight=2, min=30, steps=[
                    dict(anim="fling", at=26, move="stand", shoot=dict(effect="hanger", count=5, spread=200, **{"from": [0, -46]})),
                    dict(anim="idle", frames=64, move="stand")])])],
        onDeath=[dict(sound="Break", shake=True), dict(at=26, sound="Break"), dict(at=20, sound="Break"), dict(at=26, sound="Shatter", shake=True)]),
}


def main(exe, config, folder="Demo", build=False):
    with Server(exe, "--config", config) as s:
        quiet = lambda t, **a: s(t, quiet=True, **a)
        try:
            s("project_open", quiet=True, folder=folder)
        except ToolError:
            s("project_create", folder=folder, id="HauntedPantry", title="Haunted Pantry", author="Crono", description="A crab in a kettle, a snail with your mail and a wardrobe with a grudge. Made with gde-mcp.")
        for name, module in (("kettlecrab", kettlecrab), ("slimothy", slimothy), ("armoiregeddon", armoiregeddon)):
            try: quiet("sprite_delete", name=name)
            except ToolError: pass
            quiet("sprite_draw", name=name, cels=module.make(quiet))
        quiet("sprite_frames", name="armoiregeddon", canvas=dict(width=128, height=120))   # room above the horns
        effects.make(quiet)
        for i, d in EFFECTS.items(): quiet("effect_set", id=i, data=d)
        for i, d in SPELLS.items(): quiet("spell_set", id=i, data=d)
        for i, d in CREATURES.items(): quiet("creature_set", id=i, data=d)
        for c, x, y in (("Slimothy", 16, 19), ("Kettlecrab", 6, 25), ("Kettlecrab", 13, 25), ("Armoiregeddon", 21, 17)): quiet("place", creature=c, area="2C", x=x, y=y)
        s("validate")
        if build: s("mod_build", package=True)


if __name__ == "__main__":
    a = [x for x in sys.argv[1:] if not x.startswith("--")]
    sys.stdout.reconfigure(encoding="utf-8")
    main(*a, build="--build" in sys.argv)
