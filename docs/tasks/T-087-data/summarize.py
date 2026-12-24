import csv, glob, os, collections

base = os.environ.get("GO_VERIFY_RESULTS", os.path.join("artifacts", "go-verify", "results"))
print("=== HUMAN SL (app level vs KataGo human profile) ===")
for path in sorted(glob.glob(os.path.join(base, "human-*.csv"))):
    rows = list(csv.DictReader(open(path, encoding="utf-8"), delimiter=";"))
    if not rows:
        continue
    margins = []
    wins = 0
    for r in rows:
        if r["app_won"] == "1":
            wins += 1
        try:
            b = float(r["black"]); w = float(r["white"])
            m = (b - w) if r["app_color"] == "B" else (w - b)
            margins.append(m)
        except Exception:
            pass
    name = os.path.basename(path).replace(".csv", "")
    alt = "; ".join(f"{r['app_color']}:{'W' if r['app_won']=='1' else 'L'} {r['black']}:{r['white']} ({r['moves']} ход., {float(r['seconds']):.0f}с)" for r in rows)
    print(f"{name}: {wins}/{len(rows)}; margins={[round(m,1) for m in margins]}; {alt}")

print("\n=== GnuGo 9x9 ===")
path = os.path.join(base, "gnugo-9x9.csv")
rows = list(csv.DictReader(open(path, encoding="utf-8"), delimiter=";"))
groups = collections.defaultdict(list)
for r in rows:
    groups[(r["app_level"], r["app_profile"])].append(r)
for (lvl, prof), rs in groups.items():
    wins = sum(1 for r in rs if r["app_won"] == "1")
    print(f"{lvl} vs {prof}: {wins}/{len(rs)}")

for fname in ("gnugo-13x13.csv", "gnugo-19x19.csv"):
    p = os.path.join(base, fname)
    if os.path.exists(p):
        rows = list(csv.DictReader(open(p, encoding="utf-8"), delimiter=";"))
        print(f"\n=== {fname} ===")
        for r in rows:
            print(f"{r['app_level']} {r['app_color']} {r['winner']} {r['black']}:{r['white']} {r['moves']} {r['seconds']}s")

print("\n=== Internal calibration (artifacts/recheck) ===")
for path in sorted(glob.glob(os.path.join("artifacts", "recheck", "*.csv"))):
    print("--", os.path.basename(path))
    rows = list(csv.DictReader(open(path, encoding="utf-8"), delimiter=";"))
    for r in rows:
        print(f"  {r['pair']}: games={r['games']} stronger={r['stronger']} winrate={r['winrate']} margin={r['stronger_margin']}")
