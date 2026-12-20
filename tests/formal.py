# /// script
# requires-python = ">=3.10"
# dependencies = ["z3-solver==4.13.4.0"]
# ///
"""Prove the stated models by checking the negation of each claim with Z3."""
from z3 import And, Bool, If, Implies, Ints, Not, Or, Solver, get_version_string, sat, unsat

checks = 0


def prove(name, domain, claim):
    global checks
    solver = Solver()
    solver.set(timeout=5000)
    solver.add(domain)
    if solver.check() != sat:
        raise RuntimeError(f"{name}: invalid or undecidable premises")
    solver.add(Not(claim))
    result = solver.check()
    if result != unsat:
        detail = solver.model() if result == sat else solver.reason_unknown()
        raise AssertionError(f"{name}: {result} {detail}")
    print(f"UNSAT  {name}")
    checks += 1


def high(x, y):
    return If(x > y, x, y)


def low(x, y):
    return If(x < y, x, y)


def duration(a, b, left, right):
    return high(0, low(b, right) - high(a, left))


print("Z3", get_version_string())
# Store.Durations and Usage.ForRange. UTC ticks, explicit focus end or now.
a, b, c, d, left, mid, right = Ints("a b c d left mid right")
valid = And(0 <= a, a <= b, 0 <= left, left <= mid, mid <= right)
ticks = duration(a, b, left, right)
prove("bounded duration", valid, And(0 <= ticks, ticks <= b-a, ticks <= right-left))
prove("disjoint intervals contribute zero", valid, Implies(Or(b <= left, a >= right), ticks == 0))
prove("range split conserves ticks", valid,
      ticks == duration(a, b, left, mid) + duration(a, b, mid, right))
prove("two nonoverlapping focus spans fit", And(valid, b <= c, c <= d),
      ticks + duration(c, d, left, right) <= right-left)
prove("live interval stops at now", And(valid, a <= c, c <= b),
      duration(a, c, left, right) == duration(a, b, left, low(right, c)))

# Store.CountSites walks backwards. Include blank sites in the partition,
# then show that excluding any subset can only reduce the reported sum.
cursor, t, total, known = Ints("cursor t total known")
segment = And(0 <= a, a <= b)
inv = And(segment, 0 <= cursor, cursor <= b, total == b-high(a, cursor))
piece = high(0, cursor-high(a, t))
prove("site partition base", segment, b-high(a, b) == 0)
prove("site partition induction step", And(inv, 0 <= t, t <= cursor),
      total + piece == b-high(a, t))
prove("site partition final remainder", inv, total + high(0, cursor-a) == b-a)
prove("known site subtotal bound", And(inv, 0 <= t, t <= cursor, 0 <= known, known <= total),
      And(known <= total + piece, known + piece <= b-a))

# Store.ExportPage. Stable snapshot, positive unique row IDs and sorted (utc,id).
utc, row, ceiling, level, key, cut = Ints("utc row ceiling level key cut")
rows = And(0 <= left, left < right, row > 0, ceiling >= 0, utc >= 0)
eligible = And(left <= utc, utc < right, row <= ceiling, level == 0)


def query(start, last):
    return And(utc >= start, utc < right, row <= ceiling, Or(utc > start, row > last), level == 0)


page = And(rows, left <= cut, cut < right, key > 0, key <= ceiling)
later = Or(utc > cut, And(utc == cut, row > key))
prove("initial page predicate", rows, query(left, 0) == eligible)
prove("exact suffix after cursor", page, query(cut, key) == And(eligible, later))
prove("timestamp ties ordered by id", And(page, eligible, utc == cut), query(cut, key) == (row > key))
prove("exclude controls and post-snapshot IDs", page,
      Implies(Or(level != 0, row > ceiling), Not(query(cut, key))))

# BrowserCapture.Sample after the first observation. Zero tab = unknown.
# Host -1 = unreadable, 0 = internal/blank, positive = a known domain.
prev_tab, tab, prev, site = Ints("prev_tab tab prev site")
active, current = Bool("active"), Bool("current")
states = And(prev_tab >= 0, tab >= 0, prev >= -1, site >= -1)
new_tab = And(prev_tab > 0, tab > 0, prev_tab != tab)
resolved = If(site == -1, If(new_tab, 0, prev), site)
callback = And(active, current, Or(new_tab, resolved != prev))
event = And(callback, resolved > 0, Or(new_tab, prev != -1))
prove("paused or stale samples ignored", states, Implies(Or(Not(active), Not(current)), Not(callback)))
prove("unreadable or blank address cannot emit a visit", And(states, site <= 0), Not(event))
prove("same-domain tab change recorded", And(states, active, current, new_tab, site == prev, site > 0), event)
prove("exact visit predicate", states, event == And(active, current, site > 0,
      Or(new_tab, And(prev >= 0, site != prev))))
print(f"PASS {checks} claims, all negations UNSAT")
