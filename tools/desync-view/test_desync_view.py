#!/usr/bin/env python3
"""Run: python3 -I tools/desync-view/test_desync_view.py   (synthetic files: 4 copies, no game needed)."""
import io, os, sys, tempfile, unittest, zipfile
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import desync_view as dv


def diff_text(player, written, hostv, herev, log):
    return "\n".join([
        "Kingmaker Co-op difference report",
        "Written %s by P%d (player %d)" % (written, player, player),
        "Reason: a state check failed twice in a row (units.inCombat)", "",
        "State summary, host, as last received (4 values):",
        "  gold = %s" % hostv, "  k.day = 5", "  party.Amiri.hp = 10", "  story.flags = 3:abc",
        "", "State summary, this copy (4 values):",
        "  gold = %s" % herev, "  k.day = 6", "  party.Amiri.hp = 10", "  story.flags = 3:abc", "",
        "Recent log here (corrections and notes, oldest first):"] + ["  " + l for l in log]) + "\n"


class T(unittest.TestCase):
    def test_four_players(self):
        with tempfile.TemporaryDirectory() as d:
            bundle = os.path.join(d, "report-20261208-010101-desync")
            os.makedirs(bundle)
            for n, t in ((1, "10:00:03"), (2, "10:00:01"), (3, "10:00:05")):
                buf = io.BytesIO()
                with zipfile.ZipFile(buf, "w") as z:
                    z.writestr("diff-x.txt", diff_text(n, "2026-12-08 " + t, "100", "1%d0" % n, ["%s.100 Amiri took a hit" % t, "%s.200 gold changed" % t]))
                with open(os.path.join(bundle, "player%d.zip" % n), "wb") as fh: fh.write(buf.getvalue())
            rep, logs = dv.gather([bundle])
            cols, rows, diff, firsts, notes = dv.build_model(rep, logs)
            self.assertEqual(cols, ["host", "player 1", "player 2", "player 3"])
            self.assertEqual(firsts[0][1], "player 2")           # earliest in time
            self.assertEqual(set(diff), {"gold", "k.day"})
            self.assertEqual(dv.system_of("k.day"), "kingdom")
            self.assertEqual(dv.system_of("gold"), "inventory")
            self.assertEqual(dv.system_of("party.Amiri.hp"), "units")
            self.assertEqual(dv.system_of("story.flags"), "quests")
            out = os.path.join(d, "o.html")
            self.assertEqual(dv.main([bundle, "-o", out]), 0)
            page = open(out, encoding="utf-8").read()
            self.assertIn("First divergence in time", page)
            self.assertIn("player 3", page)
            self.assertIn("Kingdom", page)
            self.assertIn('href="#log-', page)

    def test_each_player_against_its_own_report(self):
        # fourth review pass: P1 matched the host at 10:00 (100), P2 matched it at 11:00 (200): nobody differs on gold
        with tempfile.TemporaryDirectory() as d:
            for n, t, v in ((2, "11:00:00", "200"), (1, "10:00:00", "100")):
                with open(os.path.join(d, "diff-p%d.txt" % n), "w") as fh: fh.write(diff_text(n, "2026-12-08 " + t, v, v, []))
            rep, logs = dv.gather([d])
            cols, rows, diff, firsts, notes = dv.build_model(rep, logs)
            self.assertNotIn("gold", diff)
            self.assertEqual(rows["gold"]["host"], "200")       # the newest host value is shown
            self.assertIn("k.day", diff)

    def test_nothing_found(self):
        with tempfile.TemporaryDirectory() as d:
            self.assertEqual(dv.main([d, "-o", os.path.join(d, "o.html")]), 2)


if __name__ == "__main__":
    unittest.main(verbosity=1)
