#!/usr/bin/env python3
# The PC test queue: a plain script, no Claude session. See README.md beside this file.
#
#   pcqueue.py run [--config F] [--once]   the runner (Windows scheduled task; survives reboots; PC only)
#   pcqueue.py check [--config F]          are the paths, git push and the game dlls there? (PC, before install)
#   pcqueue.py release | hold [--config F] take the local HOLD file away / put it back (PC)
#   pcqueue.py submit --id ID --title T (--scenarios a,b | --kind rerun-failed|suite|full | --kind fixtures --scenarios build-a,b) [...]
#   pcqueue.py status [--repo URL]         the PC's status.md from the exchange branch (cloud or PC)
#   pcqueue.py results [ID] [--repo URL]   a job's result files from the exchange branch
#   pcqueue.py --selftest                  no game, no PC, a local bare repo as the remote (CI)
#
# The two sides never talk to each other: the cloud pushes jobs/<id>.json to the branch `pc-queue`, the PC pushes
# results/<id>/, status.md/status.json and history/test-history.tsv to the same branch. Python 3 standard library only.
import argparse, datetime, glob, json, os, re, shutil, socket, subprocess, sys, tempfile, time

BRANCH = 'pc-queue'
HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
HEARTBEAT_SEC = 900
PENDING, DONE_STATES = 'pending', ('PASS', 'FAIL', 'RED', 'ABANDONED', 'CANCELLED', 'BUILD-FAILED', 'NOTHING-TO-RUN')


def now():
    return datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ')


def sh(args, cwd=None, check=True, timeout=300, env=None):
    r = subprocess.run(args, cwd=cwd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=timeout, env=env)
    out = r.stdout.decode('utf-8', 'replace')
    if check and r.returncode:
        raise RuntimeError('%s failed (%d): %s' % (' '.join(args), r.returncode, out[-600:]))
    return r.returncode, out


# ------------------------------------------------------------------ the exchange branch (git, both sides)

def git_identity(d):
    sh(['git', 'config', 'user.name', os.environ.get('PCQ_GIT_NAME', 'pcqueue')], cwd=d)
    sh(['git', 'config', 'user.email', os.environ.get('PCQ_GIT_EMAIL', 'pcqueue@users.noreply.github.com')], cwd=d)


def open_exchange(dirpath, remote, create=False):
    """A clone of the exchange branch in dirpath (made when missing, updated when there). With create=True an empty
    remote branch is started as an orphan commit. Returns dirpath."""
    if not os.path.isdir(os.path.join(dirpath, '.git')):
        os.makedirs(os.path.dirname(dirpath) or '.', exist_ok=True)
        rc, _ = sh(['git', 'clone', '--quiet', '--branch', BRANCH, '--single-branch', remote, dirpath], check=False, timeout=600)
        if rc:
            if not create:
                raise RuntimeError('no branch %s on %s yet (nothing submitted?)' % (BRANCH, remote))
            shutil.rmtree(dirpath, ignore_errors=True)
            sh(['git', 'init', '--quiet', dirpath])
            sh(['git', 'checkout', '--quiet', '--orphan', BRANCH], cwd=dirpath)
            sh(['git', 'remote', 'add', 'origin', remote], cwd=dirpath)
            git_identity(dirpath)
            open(os.path.join(dirpath, 'README.md'), 'w').write(
                'Exchange branch of the PC test queue (tools/pcqueue). jobs/ is written by the cloud, results/, status.* and history/ by the PC.\n')
            sh(['git', 'add', '-A'], cwd=dirpath)
            sh(['git', 'commit', '--quiet', '-m', 'pc-queue: start the exchange branch'], cwd=dirpath)
            push(dirpath)
    git_identity(dirpath)
    pull(dirpath)
    return dirpath


def pull(d):
    rc, out = sh(['git', 'fetch', '--quiet', 'origin', BRANCH], cwd=d, check=False, timeout=300)
    if rc:
        return False
    rc, _ = sh(['git', 'merge', '--quiet', '--no-edit', 'FETCH_HEAD'], cwd=d, check=False)
    if rc:   # divergent history of our own: keep the remote's jobs, our files win on conflicts
        sh(['git', 'merge', '--abort'], cwd=d, check=False)
        sh(['git', 'merge', '--quiet', '--no-edit', '-X', 'ours', 'FETCH_HEAD'], cwd=d, check=False)
    return True


def push(d, message=None, tries=4):
    """Commit what changed (when message) and push, merging in the other side's commits on a rejection."""
    if message:
        sh(['git', 'add', '-A'], cwd=d)
        rc, _ = sh(['git', 'diff', '--cached', '--quiet'], cwd=d, check=False)
        if rc == 0:
            return True
        sh(['git', 'commit', '--quiet', '-m', message], cwd=d)
    for i in range(tries):
        rc, out = sh(['git', 'push', '--quiet', 'origin', 'HEAD:refs/heads/' + BRANCH], cwd=d, check=False, timeout=300)
        if rc == 0:
            return True
        pull(d)
        time.sleep(2 * (i + 1))
    return False


# ------------------------------------------------------------------ jobs

def job_problems(j):
    p = []
    if not re.match(r'^[A-Za-z0-9][A-Za-z0-9._-]{2,80}$', str(j.get('id', ''))):
        p.append('id must be 3-80 letters, digits, . _ -')
    kind = j.get('kind', 'scenarios')
    if kind not in ('scenarios', 'rerun-failed', 'suite', 'full', 'soak', 'fixtures'):
        p.append('kind must be scenarios, rerun-failed, suite, full, soak or fixtures')
    if kind == 'soak':
        if not isinstance(j.get('minutes', 240), int) or not 10 <= j.get('minutes', 240) <= 720:
            p.append('soak minutes must be 10-720')
        if j.get('size', 4) not in (2, 3, 4):
            p.append('soak size must be 2, 3 or 4')
        if not re.match(r'^[A-Za-z0-9 ,=._:/-]*$', str(j.get('options') or '')):
            p.append('soak options: letters, digits, space and , = . _ : / - only')
    if kind in ('scenarios', 'fixtures'):
        sc = j.get('scenarios')
        if not sc or not all(re.match(r'^[A-Za-z0-9._-]+$', str(s)) for s in sc):
            p.append('kind %s needs a list of scenario names' % kind)
        elif kind == 'scenarios' and any(str(s).startswith('build-') for s in sc):
            # job 2026-12-15-build-fixtures: "--kind scenarios --scenarios build-dungeon-stage,..." ran 0 scenarios (fullsuite never
            # runs recipes in a normal run); kind fixtures builds them in order, installs the saves and runs check-<tag>
            p.append('build-* recipes run only in a fixtures job: --kind fixtures --scenarios %s' % ','.join(str(s) for s in sc))
    if kind == 'fixtures' and j.get('scenarios') and not any(str(s).startswith('build-') for s in j['scenarios']):
        # job 2026-12-16-rerun-round10: --kind fixtures with dlc2-hire-4, sr-wait ... built nothing, ran 0 scenarios, recorded PASS
        p.append('kind fixtures needs at least one build-* recipe; use kind scenarios for tests whose fixtures already exist')
    if kind not in ('scenarios', 'fixtures') and j.get('scenarios'):
        # 2026-12-14: a 'suite' job with --scenarios ran the whole suite (200+ tests) instead of the 7 named
        p.append('scenarios are only for kind scenarios (kind %s runs its own list)' % kind)
    if j.get('table') not in (None, 0, 3, 4):
        p.append('table must be 3 or 4')
    for k, v in (j.get('env') or {}).items():
        if not re.match(r'^KC_[A-Z0-9_]+$', k) or k in ('KC_ROOT', 'KC_LOCAL', 'KC_OUT', 'KC_MAX_COPIES'):
            p.append('env %s not allowed (KC_ names only; the runner owns KC_ROOT, KC_LOCAL, KC_OUT, KC_MAX_COPIES)' % k)
    for b in j.get('bring_back') or []:
        try:
            re.compile(b)
        except re.error as e:
            p.append('bring_back %r: %s' % (b, e))
    return p


def read_jobs(ex):
    jobs = []
    for f in sorted(glob.glob(os.path.join(ex, 'jobs', '*.json'))):
        try:
            j = json.load(open(f, encoding='utf-8'))
            j['_file'] = f
            jobs.append(j)
        except Exception as e:
            jobs.append({'id': os.path.basename(f)[:-5], '_file': f, '_broken': str(e)})
    return jobs


def result_state(ex, jid):
    f = os.path.join(ex, 'results', jid, 'RESULT.json')
    if os.path.exists(f):
        try:
            return json.load(open(f, encoding='utf-8')).get('state')
        except Exception:
            return 'FAIL'
    return None


def pending_jobs(ex):
    """Jobs with no RESULT.json, by priority (higher first) then id; a job whose `after` is not finished waits."""
    jobs = read_jobs(ex)
    done = {j['id'] for j in jobs if result_state(ex, j['id'])}
    out = [j for j in jobs if j['id'] not in done and not j.get('_broken')]
    ready = [j for j in out if not j.get('after') or all(a in done for a in j['after'] if isinstance(a, str))]
    return sorted(ready, key=lambda j: (-int(j.get('priority', 0)), j['id'])), out, jobs


# ------------------------------------------------------------------ the PC side

def load_config(path):
    c = json.load(open(path, encoding='utf-8'))
    c.setdefault('repo', DEFAULT_ROOT)
    c.setdefault('python', 'python')
    c.setdefault('remote', 'origin')
    c.setdefault('maxCopies', 4)
    c.setdefault('maxAttempts', 2)
    c.setdefault('gameProcessName', 'Kingmaker')
    c.setdefault('pollSeconds', 60)
    c.setdefault('minFreeGB', 20)
    c.setdefault('fullsuiteEnv', {})
    c['_local'] = os.path.join(c['repo'], 'local')
    c['_pq'] = os.path.join(c['_local'], 'pcqueue')
    return c


def to_bash(p):
    p = p.replace('\\', '/')
    return '/' + p[0].lower() + p[2:] if re.match(r'^[A-Za-z]:', p) else p


def game_running(cfg, ours=()):
    """Another game copy is up (a hand-started test, the old queue, tonight's overnight run). Looks at process names."""
    if os.name != 'nt':
        return False
    rc, out = sh(['tasklist', '/FI', 'IMAGENAME eq %s.exe' % cfg['gameProcessName'], '/FO', 'CSV', '/NH'], check=False, timeout=60)
    return bool(re.search(r'"%s\.exe"' % re.escape(cfg['gameProcessName']), out, re.I))


def free_gb(path):
    try:
        return shutil.disk_usage(path).free / 2 ** 30
    except OSError:
        return 1e9


def write_json(path, obj):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + '.tmp'
    json.dump(obj, open(tmp, 'w', encoding='utf-8'), indent=1, sort_keys=True)
    os.replace(tmp, path)


def tail(path, n):
    try:
        return ''.join(open(path, encoding='utf-8', errors='replace').readlines()[-n:])
    except OSError:
        return ''


def run_prefix(jid, attempt):
    """Run-id prefix of a job's chunks: unique per job and attempt. It was the first 8 letters of the id, i.e. the date, so
    two jobs of one day got the same run ids and the second took the first's result files (PC, 2026-12-11)."""
    import hashlib
    return 'q%s%d' % (hashlib.sha1(jid.encode()).hexdigest()[:8], attempt)


def keep_tail(path, n):
    """Cut a file down to its last n lines. The tail is read first: open(path, 'w') truncates before it is read."""
    t = tail(path, n)
    open(path, 'w', encoding='utf-8').write(t)


def head_and_tail(lines, head, tail):
    """The first head and the last tail of lines, with one line saying how many were cut between them."""
    if len(lines) <= head + tail:
        return list(lines)
    return list(lines[:head]) + ['(cut: %d matching lines between the first %d and the last %d of this file)' % (len(lines) - head - tail, head, tail)] + list(lines[-tail:])


def count_states(done_tsv):
    """Last state of each scenario in a done.tsv (scenario<TAB>state...)."""
    last = {}
    try:
        for line in open(done_tsv, encoding='utf-8', errors='replace'):
            p = line.rstrip('\n').split('\t')
            if len(p) >= 2 and p[0]:
                last[p[0]] = p[1]
    except OSError:
        pass
    counts = {}
    for s in last.values():
        counts[s] = counts.get(s, 0) + 1
    return last, counts


def render_status(st):
    lines = ['# PC test queue: %s' % st.get('state', '?'), '',
             'updated %s on %s, runner %s' % (st.get('updated'), st.get('host'), st.get('runner_started')), '']
    if st.get('hold'):
        lines.append('HOLD: %s' % st['hold'])
    if st.get('job'):
        lines.append('job `%s` (%s), started %s, attempt %s, main %s' % (st['job'], st.get('title', ''), st.get('job_started'), st.get('attempt'), st.get('sha', '?')))
        lines.append('scenarios finished so far: %s %s' % (st.get('finished', 0), json.dumps(st.get('counts', {}), sort_keys=True)))
        if st.get('last_lines'):
            lines += ['', '```', st['last_lines'].rstrip(), '```']
    lines += ['', 'queued: %s' % (', '.join(st.get('queued') or []) or 'nothing'),
              'recent: %s' % (', '.join('%s=%s' % kv for kv in (st.get('recent') or [])) or 'none')]
    if st.get('note'):
        lines += ['', st['note']]
    return '\n'.join(lines) + '\n'


class Runner:
    def __init__(self, cfg):
        self.cfg = cfg
        self.pq = cfg['_pq']
        os.makedirs(self.pq, exist_ok=True)
        self.ex = os.path.join(self.pq, 'exchange')
        self.state_file = os.path.join(self.pq, 'state.json')
        self.started = now()
        self.host = socket.gethostname()
        self.last_beat = 0.0
        self.recent = []
        self.log_file = os.path.join(self.pq, 'runner.log')

    def log(self, m):
        line = '%s %s' % (now(), m)
        print(line, flush=True)
        try:
            open(self.log_file, 'a', encoding='utf-8').write(line + '\n')
        except OSError:
            pass

    def remote_url(self):
        return sh(['git', 'remote', 'get-url', self.cfg['remote']], cwd=self.cfg['repo'])[1].strip()

    def sync(self):
        try:
            if not os.path.isdir(os.path.join(self.ex, '.git')):
                open_exchange(self.ex, self.cfg.get('exchangeRemote') or self.remote_url(), create=True)
            else:
                pull(self.ex)
            return True
        except Exception as e:
            self.log('exchange sync failed: %s' % e)
            return False

    def hold_reason(self):
        if os.path.exists(os.path.join(self.pq, 'HOLD')):
            return 'local HOLD file (pcqueue.py release takes it away)'
        if os.path.exists(os.path.join(self.ex, 'control', 'hold')):
            return 'control/hold on the exchange branch'
        if free_gb(self.cfg['_local']) < self.cfg['minFreeGB']:
            return 'less than %s GB free on the disk of local/' % self.cfg['minFreeGB']
        return None

    def beat(self, st, force=False):
        if not force and time.time() - self.last_beat < HEARTBEAT_SEC:
            return
        self.last_beat = time.time()
        st.update({'updated': now(), 'host': self.host, 'runner_started': self.started, 'recent': self.recent[-8:]})
        try:
            write_json(os.path.join(self.ex, 'status.json'), st)
            open(os.path.join(self.ex, 'status.md'), 'w', encoding='utf-8').write(render_status(st))
            push(self.ex, 'status: %s' % st.get('state'))
        except Exception as e:
            self.log('status push failed: %s' % e)

    def loop(self, once=False):
        self.log('runner started on %s, repo %s' % (self.host, self.cfg['repo']))
        self.recover()
        while True:
            self.sync()
            st = {'state': 'idle'}
            ready, waiting, _ = pending_jobs(self.ex) if os.path.isdir(self.ex) else ([], [], [])
            st['queued'] = [j['id'] for j in waiting]
            hold = self.hold_reason()
            if hold:
                st.update(state='hold', hold=hold)
            elif ready and game_running(self.cfg):
                st.update(state='waiting', note='a game copy that this runner did not start is running; not starting a job until it is gone')
            elif ready:
                self.run_job(ready[0], st, self.batch_for(ready[0], ready))
                if once:
                    return
                continue
            self.beat(st, force=self.last_state != st['state'] if hasattr(self, 'last_state') else True)
            self.last_state = st['state']
            if once:
                return
            time.sleep(self.cfg['pollSeconds'])

    def recover(self):
        """After a reboot or a crash: a job still marked running gets one more try (its passed scenarios are in the
        history, so they are not run again), or is abandoned after maxAttempts."""
        try:
            s = json.load(open(self.state_file, encoding='utf-8'))
        except Exception:
            return
        if s.get('current'):
            self.log('job %s was running when the runner stopped (attempt %s)' % (s['current'], s.get('attempt')))
            s['interrupted'] = s.get('batch') or s['current']   # every job of the batch that was running
            write_json(self.state_file, s)

    # ---- one job (or one batch of jobs that can share a run)
    def batch_for(self, lead, ready):
        """The ready jobs that can run in one fullsuite run with `lead` (2026-12-13): plain scenario jobs with the same ref,
        table size, prelude, environment and time limit. One build and one boot serve them all, the scenarios are shared
        out over both pairs instead of one small job leaving a pair idle, and a scenario named by two jobs runs once.
        Each job still gets its own RESULT.json and done.tsv (filtered to its scenarios). `batchJobs: false` turns it off."""
        def key(j):
            return (j.get('kind', 'scenarios'), j.get('ref') or 'origin/main', int(j.get('table') or 0), j.get('prelude') or '',
                    json.dumps(j.get('env') or {}, sort_keys=True), float(j.get('timeout_hours', 14)))
        if not self.cfg.get('batchJobs', True) or lead.get('kind', 'scenarios') != 'scenarios' or job_problems(lead):
            return [lead]
        out, names = [lead], set(lead['scenarios'])
        for j in ready:
            if j is lead or key(j) != key(lead) or job_problems(j):
                continue
            if len(names | set(j['scenarios'])) > int(self.cfg.get('batchMaxScenarios', 40)):
                continue
            out.append(j)
            names |= set(j['scenarios'])
        return out

    def finish(self, job, state, detail, started, attempt, st, extra=None):
        res_dir = os.path.join(self.ex, 'results', job['id'])
        res = {'id': job['id'], 'state': state, 'detail': detail, 'started': started, 'finished': now(), 'attempt': attempt,
               'sha': st.get('sha'), 'counts': st.get('counts', {}), 'host': self.host}
        res.update(extra or {})
        os.makedirs(res_dir, exist_ok=True)
        write_json(os.path.join(res_dir, 'RESULT.json'), res)
        self.recent.append((job['id'], state))
        self.log('job %s: %s %s' % (job['id'], state, detail))

    def run_job(self, job, st, batch=None):
        cfg = self.cfg
        batch = batch or [job]
        try:
            s = json.load(open(self.state_file, encoding='utf-8'))
        except Exception:
            s = {}
        attempts = {}
        for j in batch:
            attempts[j['id']] = (s.get('attempts') or {}).get(j['id'], 0) + 1
            s.setdefault('attempts', {})[j['id']] = attempts[j['id']]
        jid = job['id']
        interrupted = s.get('interrupted')
        interrupted = set(interrupted if isinstance(interrupted, list) else [interrupted] if interrupted else [])
        s['current'], s['attempt'], s['batch'] = jid, attempts[jid], [j['id'] for j in batch]
        write_json(self.state_file, s)
        started = now()
        ids = [j['id'] for j in batch]
        st.update(state='running', job=jid, title=job.get('title', '') + (' (+ %d merged: %s)' % (len(batch) - 1, ', '.join(ids[1:])) if len(batch) > 1 else ''),
                  job_started=started, attempt=attempts[jid])
        self.beat(st, force=True)
        run = []
        try:
            for j in batch:   # refused, abandoned or cancelled jobs end at once; the rest run together
                probs = job_problems(j)
                if probs:
                    self.finish(j, 'RED', 'job refused: ' + '; '.join(probs), started, attempts[j['id']], st)
                elif j['id'] in interrupted and attempts[j['id']] > cfg['maxAttempts']:
                    self.finish(j, 'ABANDONED', 'interrupted %d times (reboot or crash)' % (attempts[j['id']] - 1), started, attempts[j['id']], st)
                elif os.path.exists(os.path.join(self.ex, 'control', 'cancel-' + j['id'])):
                    self.finish(j, 'CANCELLED', 'control/cancel-%s' % j['id'], started, attempts[j['id']], st)
                else:
                    run.append(j)
            if run:
                lead = run[0]
                outcome = self.execute(lead, st, attempts[lead['id']], members=run)
                self.split_results(run, outcome, started, attempts, st)
        except Exception as e:
            detail = 'runner error: %s' % e
            self.log(detail)
            done = {j for j, _ in self.recent}
            for j in run:
                if j['id'] not in done:
                    self.finish(j, 'RED', detail, started, attempts[j['id']], st)
        finally:
            s = json.load(open(self.state_file, encoding='utf-8')) if os.path.exists(self.state_file) else {}
            s['current'] = None
            s.pop('interrupted', None)
            s.pop('batch', None)
            write_json(self.state_file, s)
        self.publish_history()
        last = self.recent[-1] if self.recent else (jid, '?')
        st.update(state='idle', job=None, finished=0, counts={}, last_lines='', note='last job: %s %s' % last)
        st['queued'] = [j['id'] for j in pending_jobs(self.ex)[1]]
        self.beat(st, force=True)

    def split_results(self, run, outcome, started, attempts, st):
        """One RESULT.json per job of a batch. The lead's folder has every file; each other job gets the same files with
        done.tsv cut down to its own scenarios, and its state from those scenarios alone."""
        state, detail, out_dir, refused = outcome
        lead = run[0]
        lead_dir = os.path.join(self.ex, 'results', lead['id'])
        merged = [j['id'] for j in run] if len(run) > 1 else None
        last, _ = count_states(os.path.join(out_dir, 'done.tsv')) if out_dir else ({}, {})
        for j in run:
            if j['id'] in refused:
                self.finish(j, 'RED', refused[j['id']], started, attempts[j['id']], st, {'batch': merged})
                continue
            res_dir = os.path.join(self.ex, 'results', j['id'])
            if j is not lead and os.path.isdir(lead_dir):
                os.makedirs(res_dir, exist_ok=True)
                for root, dirs, names in os.walk(lead_dir):
                    for n in names:
                        if n in ('RESULT.json', 'done.tsv'):
                            continue
                        src = os.path.join(root, n)
                        dst = os.path.join(res_dir, os.path.relpath(src, lead_dir))
                        os.makedirs(os.path.dirname(dst), exist_ok=True)
                        shutil.copy(src, dst)
            if len(run) == 1 or state in ('BUILD-FAILED',) or (state == 'RED' and not last):
                self.finish(j, state, detail, started, attempts[j['id']], st, {'batch': merged})
                continue
            mine = set(j['scenarios'])
            src = os.path.join(out_dir, 'done.tsv')
            lines = [l for l in open(src, encoding='utf-8', errors='replace') if l.split('\t', 1)[0] in mine] if os.path.exists(src) else []
            open(os.path.join(res_dir, 'done.tsv'), 'w', encoding='utf-8').writelines(lines)
            own = {k: v for k, v in last.items() if k in mine}
            counts = {}
            for v in own.values():
                counts[v] = counts.get(v, 0) + 1
            bad = sum(n for k, n in counts.items() if k in ('FAIL', 'HUNG-OR-CRASHED', 'NO-STEPS'))
            if state == 'RED':
                js, jd = 'RED', detail
            elif not own:
                js, jd = 'NOTHING-TO-RUN', 'none of its scenarios ran in the batch (preflight or a skip left them out); see plan.txt'
            else:
                js, jd = ('FAIL' if bad else 'PASS'), '%d scenarios: %s' % (len(own), json.dumps(counts, sort_keys=True))
            st['counts'] = counts
            self.finish(j, js, jd + ' (batch of %d jobs led by %s)' % (len(run), lead['id']), started, attempts[j['id']], st, {'batch': merged})

    def bash(self, cmd, logname, checkout):
        cfg = self.cfg
        sh_path = os.path.join(self.pq, 'step.sh')
        mono = to_bash(cfg['monoBin']) if cfg.get('monoBin') else ''
        body = 'export COOP_PYTHON=%s\n%scd "%s"\n%s\n' % (cfg['python'], 'export PATH="%s":"$PATH"\n' % mono if mono else '', to_bash(checkout), cmd)
        open(sh_path, 'w', encoding='utf-8', newline='\n').write(body)
        with open(logname, 'wb') as lf:
            return subprocess.call([cfg.get('bash', 'bash'), to_bash(sh_path)], stdout=lf, stderr=subprocess.STDOUT)

    def execute(self, job, st, attempt, members=None):
        """(state, detail, out folder or None, {job id: reason} of batch members refused after the checkout)."""
        self.refused = {}
        self.out_dir = None
        r = self._execute(job, st, attempt, members or [job])
        return r[0], r[1], self.out_dir, self.refused

    def _execute(self, job, st, attempt, members):
        cfg, jid = self.cfg, job['id']
        self.job_t0 = time.time()
        out_rel = 'pcqueue/out/' + jid
        out_dir = os.path.join(cfg['_local'], out_rel)
        os.makedirs(out_dir, exist_ok=True)
        self.out_dir = out_dir
        res_dir = os.path.join(self.ex, 'results', jid)
        os.makedirs(res_dir, exist_ok=True)
        repo = cfg['repo']
        # 1. the build of the job's ref in the runner's own checkout (never the owner's)
        ref = job.get('ref') or 'origin/main'
        if not re.match(r'^[A-Za-z0-9._/-]+$', ref):
            return 'RED', 'bad ref %r' % ref
        sh(['git', 'fetch', '--quiet', 'origin'], cwd=repo, check=False, timeout=600)
        work = os.path.join(self.pq, 'checkout')
        if not os.path.isdir(work):
            sh(['git', 'worktree', 'add', '--detach', work, ref if ref.startswith('origin/') or re.match('^[0-9a-f]{7,40}$', ref) else 'origin/' + ref], cwd=repo)
        else:
            sh(['git', 'checkout', '-qf', '--detach', ref if ref.startswith('origin/') or re.match('^[0-9a-f]{7,40}$', ref) else 'origin/' + ref], cwd=work)
        st['sha'] = sh(['git', 'rev-parse', '--short', 'HEAD'], cwd=work)[1].strip()
        full_sha = sh(['git', 'rev-parse', 'HEAD'], cwd=work)[1].strip()
        keep = []
        for m in members:   # a job that needs a fix: refuse a ref that does not have it yet (each job of a batch on its own)
            if m.get('min_sha_after'):
                rc, _ = sh(['git', 'merge-base', '--is-ancestor', m['min_sha_after'], 'HEAD'], cwd=work, check=False)
                if rc:
                    self.refused[m['id']] = '%s is not in %s (%s) yet' % (m['min_sha_after'], ref, st['sha'])
                    continue
            keep.append(m)
        if not keep:
            return 'RED', self.refused.get(jid, 'no job of the batch can run on %s' % st['sha'])
        if len(members) > 1 or keep != members:
            names, back = [], []
            for m in keep:
                names += [x for x in m.get('scenarios') or [] if x not in names]
                back += [x for x in m.get('bring_back') or [] if x not in back]
            job = dict(job, scenarios=names, bring_back=back)
        self.beat(st, force=True)
        dll = os.path.join(work, 'bin', 'mcs', 'KingmakerCoop.dll')
        build_log = os.path.join(res_dir, 'build.log')
        # 2026-12-13: a build of the same commit is reused (scenarios are inside the dll, so the same sha is the same dll);
        # jobs queued together on origin/main mostly share one, and a build with coretypes takes minutes on the PC.
        cache = os.path.join(self.pq, 'builds', full_sha, 'KingmakerCoop.dll')
        if full_sha and os.path.exists(cache) and cfg.get('reuseBuilds', True):
            os.makedirs(os.path.dirname(dll), exist_ok=True)
            shutil.copy(cache, dll)
            open(build_log, 'w', encoding='utf-8').write('reused the build of %s from %s\n' % (full_sha, cache))
            code = 0
        elif cfg.get('buildCmd'):
            code = self.bash(cfg['buildCmd'], build_log, work)
        else:
            q = lambda k: '"%s"' % cfg[k].replace('\\', '/')
            code = self.bash('COOP_SKIP_REGEN=1 tools/build-mcs.sh %s %s %s' % (q('managed'), q('harmony'), q('umm')), build_log, work)
        if code != 0 or not os.path.exists(dll):
            keep_tail(build_log, 60)
            return 'BUILD-FAILED', 'build of %s exit %s' % (st['sha'], code)
        keep_tail(build_log, 40)
        if full_sha and not os.path.exists(cache):
            os.makedirs(os.path.dirname(cache), exist_ok=True)
            shutil.copy(dll, cache)
            olds = sorted(glob.glob(os.path.join(self.pq, 'builds', '*')), key=os.path.getmtime)[:-4]   # keep the newest four
            for d in olds:
                shutil.rmtree(d, ignore_errors=True)
        if job.get('kind') == 'soak':
            return self.run_soak(job, st, dll, work, res_dir)
        # 2. the runner (tools/fullsuite/fullsuite.py of that checkout): preflight, skip-passed and rerun-failed are its defaults
        kind = job.get('kind', 'scenarios')
        env = dict(os.environ)
        env.update({str(k): str(v) for k, v in cfg['fullsuiteEnv'].items()})
        env.update({str(k): str(v) for k, v in (job.get('env') or {}).items()})
        env.update(KC_ROOT=work, KC_LOCAL=cfg['_local'], KC_OUT=out_rel, KC_PREFIX=run_prefix(jid, attempt),
                   KC_MAX_COPIES=str(min(4, int(cfg['maxCopies']))), KC_REF='origin/main' if ref == 'origin/main' else ref)
        if cfg.get('managed'):
            env.setdefault('KC_MANAGED', cfg['managed'])
        if cfg.get('data'):
            env.setdefault('KC_DATA', cfg['data'])
        state_dir = os.path.join(self.pq, 'fullsuite-state')
        os.makedirs(state_dir, exist_ok=True)
        for f in ('times.tsv', 'tested-ref.txt'):
            if os.path.exists(os.path.join(state_dir, f)):
                shutil.copy(os.path.join(state_dir, f), out_dir)
        argv = [cfg['python'], os.path.join(work, 'tools', 'fullsuite', 'fullsuite.py'), dll]
        if cfg.get('fullsuiteScript'):
            argv = [cfg['python'], cfg['fullsuiteScript'], dll]
        if kind == 'scenarios':
            env['KC_ONLY'] = ','.join(job['scenarios'])
            if job.get('force'):
                env['KC_TIER'] = 'full'
        elif kind == 'fixtures':   # fullsuite KC_BUILD: builds in order on the first pair, saves into fixtures/built, then check-<tag>
            env['KC_BUILD'] = ','.join(job['scenarios'])
            env['KC_TIER'] = 'full'
        elif kind == 'full':
            env['KC_TIER'] = 'full'
        elif kind == 'rerun-failed':
            argv.append('--rerun-failed')
            src = job.get('done_tsv')
            if src:
                argv.append(src)
        if job.get('table'):
            env['KC_TABLE'] = str(job['table'])
        if job.get('prelude'):
            env['KC_PRELUDE'] = job['prelude']
        plan_log = os.path.join(res_dir, 'plan.txt')
        with open(plan_log, 'wb') as pf:
            subprocess.call(argv + ['--plan'], stdout=pf, stderr=subprocess.STDOUT, env=env, cwd=work)
        keep_tail(plan_log, 120)
        log_path = os.path.join(res_dir, 'fullsuite.log')
        timeout = float(job.get('timeout_hours', 14)) * 3600
        t0 = time.time()
        with open(log_path, 'wb') as lf:
            proc = subprocess.Popen(argv, stdout=lf, stderr=subprocess.STDOUT, env=env, cwd=work)
            while proc.poll() is None:
                time.sleep(20 if not cfg.get('fastPoll') else 0.2)
                last, counts = count_states(os.path.join(out_dir, 'done.tsv'))
                st.update(finished=len(last), counts=counts, last_lines=tail(log_path, 8))
                self.beat(st)
                if time.time() - t0 > timeout:
                    proc.kill()
                    break
        timed_out = time.time() - t0 > timeout
        last, counts = count_states(os.path.join(out_dir, 'done.tsv'))
        st.update(finished=len(last), counts=counts)
        for f in ('times.tsv', 'tested-ref.txt'):
            if os.path.exists(os.path.join(out_dir, f)):
                shutil.copy(os.path.join(out_dir, f), state_dir)
        self.collect(job, out_dir, res_dir, log_path)
        bad = sum(n for s_, n in counts.items() if s_ in ('FAIL', 'HUNG-OR-CRASHED', 'NO-STEPS'))
        if timed_out:
            return 'RED', 'timed out after %.1f h; %d scenarios finished' % (timeout / 3600, len(last))
        if not os.path.exists(os.path.join(out_dir, 'finished.txt')):
            if not last and (proc.returncode in (0, None)):
                return 'NOTHING-TO-RUN', 'the runner finished with no scenario to run (all passed last round, or preflight left them out); see plan.txt'
            return 'RED', 'the runner did not finish (exit %s); %d scenarios finished' % (proc.returncode, len(last))
        if not last and (job.get('kind') in ('scenarios', 'fixtures', 'suite') or job.get('scenarios')):
            # job 2026-12-16-rerun-round10: a job that names its tests ran 0 and was recorded PASS
            return 'FAIL', 'NO-SCENARIOS: the job ran 0 scenarios (names that match nothing, or fixtures without a build-* recipe); see plan.txt'
        return ('FAIL' if bad else 'PASS'), '%d scenarios: %s' % (len(last), json.dumps(counts, sort_keys=True))

    def run_soak(self, job, st, dll, work, res_dir):
        """A soak (docs/soak.md): tablerun.ps1 starts the table's copies with the fixtures, writes `soak: <min> <options>` as
        the run, waits for result-<id>.txt and closes the copies; tools/soak-report.py reads the result. Not yet run on the PC."""
        cfg = self.cfg
        minutes, size = int(job.get('minutes', 240)), int(job.get('size', 4))
        options = job.get('options') or 'seed 1 guard go-on check-every 3'
        sid = 'soak-q' + re.sub(r'[^0-9a-z]', '', job['id'].lower())[-24:]
        local = cfg['_local']
        argv = cfg.get('soakCmd') or ['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
                                      os.path.join(work, 'tools', 'fullsuite', 'tablerun.ps1'), '-Local', local, '-Id', sid,
                                      '-Size', str(size), '-Fixtures', '-Dll', dll, '-Scenarios', 'soak: %d %s' % (minutes, options),
                                      '-TimeoutMin', str(minutes + 45)]
        env = dict(os.environ)
        env.update({str(k): str(v) for k, v in cfg['fullsuiteEnv'].items()})
        env['PCQ_SOAK_ID'] = sid
        log_path = os.path.join(res_dir, 'soak-run.log')
        t0 = time.time()
        with open(log_path, 'wb') as lf:
            proc = subprocess.Popen(argv, stdout=lf, stderr=subprocess.STDOUT, env=env, cwd=work)
            while proc.poll() is None:
                time.sleep(20 if not cfg.get('fastPoll') else 0.2)
                st.update(finished=0, counts={}, last_lines=tail(log_path, 8) or 'soak of %d min, %s' % (minutes, options))
                self.beat(st)
                if time.time() - t0 > (minutes + 90) * 60:
                    proc.kill()
                    return 'RED', 'soak did not end within %d min' % (minutes + 90)
        keep_tail(log_path, 200)
        result = os.path.join(local, 'autotest', 'result-%s.txt' % sid)
        if not os.path.exists(result):
            return 'RED', 'no soak result file (see soak-run.log)'
        shutil.copy(result, res_dir)
        for d in glob.glob(os.path.join(local, 'autotest', 'desync-%s-*.txt' % sid)):
            shutil.copy(d, res_dir)
        self.soak_bring_back(job, local, sid, res_dir)
        rep = os.path.join(res_dir, 'soak-report.txt')
        with open(rep, 'wb') as rf:
            code = subprocess.call([cfg['python'], os.path.join(work, 'tools', 'soak-report.py'), result], stdout=rf, stderr=subprocess.STDOUT, cwd=work)
        keep_tail(rep, 120)
        desyncs = glob.glob(os.path.join(res_dir, 'desync-*.txt'))
        st['counts'] = {'desync reports': len(desyncs)}
        if desyncs:
            return 'FAIL', 'soak: %d desync report(s)' % len(desyncs)
        return ('PASS' if code == 0 else 'FAIL'), 'soak of %d min on %d copies, report exit %d' % (minutes, size, code)

    # Soak 2026-12-14: the 4-hour soak came back with its result only. Its red flags (a 24.5 s mod frame, the joined copies'
    # tables and live heap growing) needed the per-minute samples and the copies' own log lines, which stayed on the PC.
    SOAK_BACK = [r'Co-op: handling .* took \d+ ms', r'message\(s\) took \d+ ms in one frame', r'old entr(y|ies) from the mod', r'tables: bridge',
                 r'Exception', r'BOT SOAK minute \d*[05] of', r'heap after a collection',
                 r'TryConnectUnits', r"the host's save loaded in", r"receiving the host's save"]   # the joined copies' game NRE against their loads
    SOAK_PROGRESS_MAX = 4_000_000

    def soak_bring_back(self, job, local, sid, res_dir):
        """The soak's progress file (per-minute samples of every copy; the tail when it is very large) and the copies' log
        lines that explain its flags (SOAK_BACK and the job's bring_back), from logs written during the job, into
        soak-bring-back.txt."""
        prog = os.path.join(local, 'autotest', 'soak-progress-%s.txt' % sid)
        if os.path.exists(prog):
            dest = os.path.join(res_dir, os.path.basename(prog))
            if os.path.getsize(prog) <= self.SOAK_PROGRESS_MAX:
                shutil.copy(prog, dest)
            else:
                with open(prog, 'rb') as f:
                    f.seek(-self.SOAK_PROGRESS_MAX, os.SEEK_END)
                    data = f.read()
                with open(dest, 'wb') as f:
                    f.write(b'(cut: the last %d bytes of %d)\n' % (len(data), os.path.getsize(prog)) + data[data.find(b'\n') + 1:])
        pats = [re.compile(p) for p in self.SOAK_BACK + list(job.get('bring_back') or [])]
        found = []
        for g in self.cfg.get('logGlobs') or []:
            for f in sorted(glob.glob(g)):
                if os.path.getmtime(f) < getattr(self, 'job_t0', 0) - 60 or os.path.getsize(f) > 200_000_000:
                    continue
                n = 0
                for line in open(f, encoding='utf-8', errors='replace'):
                    if n < 400 and any(p.search(line) for p in pats):
                        found.append('%s: %s' % ('/'.join(re.split(r'[\\/]', f)[-4:]), line.rstrip()[:300]))   # no home folder in a pushed file
                        n += 1
        open(os.path.join(res_dir, 'soak-bring-back.txt'), 'w', encoding='utf-8').write(
            '\n'.join(found[:3000]) + '\n' if found else '(no copy log lines matched; logGlobs: %s)\n' % (self.cfg.get('logGlobs') or 'not set'))

    # bring-back.txt, per log file: the first BACK_HEAD and the last BACK_TAIL matching lines (round 9, 2026-12-16: with only
    # the first 60 per file, the host's log of a table chunk was used up by the fixture and the first half of
    # twins-taldor-leave, and its lines at the failure never came back; with a cap of 600 in all, the last copies' logs
    # were cut too). A failure is near a log's end, so the tail matters most.
    BACK_HEAD, BACK_TAIL, BACK_MAX = 20, 200, 4000

    def collect(self, job, out_dir, res_dir, log_path):
        """Copy the small result files, the failing chunks' outputs and the lines the job asked to bring back."""
        for f in ('done.tsv', 'summary.md', 'times.tsv'):
            if os.path.exists(os.path.join(out_dir, f)):
                shutil.copy(os.path.join(out_dir, f), res_dir)
        keep_tail(log_path, 300)
        collect_chunks(out_dir, os.path.join(res_dir, 'chunks'))
        pats = [re.compile(p) for p in (job.get('bring_back') or [])]
        if pats:
            found, files = [], []
            for root, dirs, names in os.walk(out_dir):
                dirs[:] = [d for d in dirs if d != 'rec']
                files += [os.path.join(root, n) for n in names if n.endswith(('.out', '.txt', '.log', '.md'))]
            for g in self.cfg.get('logGlobs') or []:   # the copies' own logs, e.g. D:\kc\copy-a\Mods\KingmakerCoop\logs\*.log
                files += [f for f in glob.glob(g) if os.path.getmtime(f) >= getattr(self, 'job_t0', 0) - 60]   # only logs written during this job
            for f in sorted(files):
                if os.path.getsize(f) > 200_000_000:
                    continue
                name = os.path.relpath(f, out_dir) if f.startswith(out_dir) else f
                hits = [line.rstrip()[:300] for line in open(f, encoding='utf-8', errors='replace') if any(p.search(line) for p in pats)]
                found += ['%s: %s' % (name, x) for x in head_and_tail(hits, self.BACK_HEAD, self.BACK_TAIL)]
            if len(found) > self.BACK_MAX:
                found = found[:self.BACK_MAX] + ['(cut: %d more lines; the per-file limit is the first %d and last %d)' % (len(found) - self.BACK_MAX, self.BACK_HEAD, self.BACK_TAIL)]
            open(os.path.join(res_dir, 'bring-back.txt'), 'w', encoding='utf-8').write('\n'.join(found) + '\n')

    def publish_history(self):
        h = os.path.join(self.cfg['_local'], 'test-history.tsv')
        if os.path.exists(h):
            os.makedirs(os.path.join(self.ex, 'history'), exist_ok=True)
            shutil.copy(h, os.path.join(self.ex, 'history', 'test-history.tsv'))
        ok = push(self.ex, 'results: %s' % (self.recent[-1][0] if self.recent else ''))
        if not ok:
            self.log('result push failed; it stays in the exchange clone and goes with the next push')


def cmd_check(cfg):
    problems = []
    for k in ('repo', 'bash', 'managed', 'harmony', 'umm', 'data'):
        if cfg.get(k) and not os.path.exists(cfg[k]):
            problems.append('missing %s: %s' % (k, cfg[k]))
    for k in ('repo', 'bash', 'managed', 'harmony', 'umm'):
        if not cfg.get(k):
            problems.append('config has no %s' % k)
    for k in ('repo', 'managed', 'harmony', 'umm', 'bash', 'monoBin', 'python', 'data'):
        v = str(cfg.get(k) or '')
        if v and k != 'python' and re.match(r'^[Cc]:', v):
            problems.append('%s is on C: (%s); everything installs on D:' % (k, v))
    r = Runner(cfg)
    try:
        url = r.remote_url()
        rc, out = sh(['git', 'ls-remote', '--heads', cfg['remote'], BRANCH], cwd=cfg['repo'], check=False)
        print('remote %s: reachable (%s)' % (cfg['remote'], 'branch %s exists' % BRANCH if BRANCH in out else 'branch %s not there yet, the runner makes it' % BRANCH))
        if not os.path.isdir(os.path.join(r.ex, '.git')):
            open_exchange(r.ex, cfg.get('exchangeRemote') or url, create=True)
        push(r.ex)
        print('push to %s works' % BRANCH)
    except Exception as e:
        problems.append('git: %s' % e)
    print('free disk for local/: %.0f GB' % free_gb(cfg['_local']) if os.path.isdir(cfg['_local']) else 'local/ not there')
    for p in problems:
        print('PROBLEM:', p)
    print('check: %s' % ('ok' if not problems else 'not ok'))
    return 1 if problems else 0


# ------------------------------------------------------------------ the cloud side (also works on the PC)

def default_remote():
    rc, out = sh(['git', 'remote', 'get-url', 'origin'], cwd=DEFAULT_ROOT, check=False)
    return out.strip() if rc == 0 else None


def ex_clone(remote, create=False):
    d = tempfile.mkdtemp(prefix='pcq-')
    ex = os.path.join(d, 'x')
    open_exchange(ex, remote or default_remote(), create=create)
    return ex


def cmd_submit(a):
    j = {'id': a.id, 'title': a.title or a.id, 'kind': a.kind or ('scenarios' if a.scenarios else None),
         'ref': a.ref, 'submitted': now()}
    if a.scenarios:
        j['scenarios'] = [s for s in re.split(r'[ ,]+', a.scenarios) if s]
    for k, v in (('table', a.table), ('priority', a.priority), ('prelude', a.prelude), ('after', a.after.split(',') if a.after else None),
                 ('min_sha_after', a.min_sha_after), ('bring_back', a.bring_back or None), ('done_tsv', a.done_tsv)):
        if v:
            j[k] = v
    if a.minutes:
        j['minutes'] = a.minutes
    if a.size:
        j['size'] = a.size
    if a.options:
        j['options'] = a.options
    if a.force:
        j['force'] = True
    if a.env:
        j['env'] = dict(e.split('=', 1) for e in a.env)
    j = {k: v for k, v in j.items() if v is not None}
    probs = job_problems(j)
    if probs:
        print('refused:', '; '.join(probs))
        return 2
    ex = ex_clone(a.repo, create=True)
    f = os.path.join(ex, 'jobs', a.id + '.json')
    if os.path.exists(f) or result_state(ex, a.id):
        print('job %s already exists' % a.id)
        return 2
    write_json(f, j)
    if not push(ex, 'submit job %s' % a.id):
        print('push failed')
        return 1
    print('submitted %s: %s' % (a.id, json.dumps(j, sort_keys=True)))
    return 0


def cmd_status(a):
    ex = ex_clone(a.repo)
    p = os.path.join(ex, 'status.md')
    print(open(p, encoding='utf-8').read() if os.path.exists(p) else 'no status yet (the runner has not pushed one)')
    ready, waiting, jobs = pending_jobs(ex)
    for j in jobs:
        print('%-40s %s' % (j['id'], result_state(ex, j['id']) or PENDING))
    return 0


def cmd_results(a):
    ex = ex_clone(a.repo)
    if not a.id:
        for f in sorted(glob.glob(os.path.join(ex, 'results', '*', 'RESULT.json'))):
            r = json.load(open(f))
            print('%-40s %-14s %s' % (r['id'], r['state'], r.get('detail', '')))
        return 0
    d = os.path.join(ex, 'results', a.id)
    for name in ('RESULT.json', 'summary.md', 'bring-back.txt', 'plan.txt'):
        p = os.path.join(d, name)
        if os.path.exists(p):
            print('=== %s' % name)
            print(open(p, encoding='utf-8', errors='replace').read())
    print('(more in results/%s/ on branch %s: done.tsv, times.tsv, chunks/, build.log, fullsuite.log)' % (a.id, BRANCH))
    return 0


# ------------------------------------------------------------------ self-test

def bad_chunks(out_dir):
    """Chunk ids done.tsv marks as anything but PASS/SKIPPED (columns: scenario, status, chunk, ...)."""
    p, out = os.path.join(out_dir, 'done.tsv'), set()
    if os.path.exists(p):
        for line in open(p, encoding='utf-8', errors='replace'):
            c = line.rstrip('\n').split('\t')
            if len(c) > 2 and c[2] and c[1] not in ('PASS', 'SKIPPED'): out.add(c[2])
    return out

def collect_chunks(out_dir, chunks, cap=1_500_000):
    """Copy the last 24 KB of each failing chunk's .out into chunks/. A chunk is failing when its text says so OR done.tsv
    marks one of its scenarios failed or HUNG-OR-CRASHED: a hung chunk's .out has no FAIL line (the runner judged it from
    the missing result), so the nightly of 2026-12-13 brought back nothing for ch2-audience-stuck and n-drop-kingdom.
    A failing chunk with no .out at all gets <chunk>.missing saying so. -> the names written."""
    bad, total, wrote = bad_chunks(out_dir), 0, []
    for f in sorted(glob.glob(os.path.join(out_dir, '*.out'))):
        txt = open(f, encoding='utf-8', errors='replace').read()
        name = os.path.basename(f)
        if (re.search(r'\bFAIL\b|HUNG|NO-STEPS|Exception', txt) or name[:-4] in bad) and total < cap:
            os.makedirs(chunks, exist_ok=True)
            keep = txt[-24000:]
            open(os.path.join(chunks, name), 'w', encoding='utf-8').write(keep)
            total += len(keep); wrote.append(name)
    for c in sorted(bad):
        if not os.path.exists(os.path.join(out_dir, c + '.out')):
            os.makedirs(chunks, exist_ok=True)
            open(os.path.join(chunks, c + '.missing'), 'w', encoding='utf-8').write('done.tsv marks chunk %s failed or hung, but the runner wrote no %s.out\n' % (c, c))
            wrote.append(c + '.missing')
    return wrote

def selftest():
    fails = []

    def check(ok, what):
        print(('ok   ' if ok else 'FAIL ') + what)
        if not ok:
            fails.append(what)
    tmp = tempfile.mkdtemp(prefix='pcq-selftest-')
    try:
        remote = os.path.join(tmp, 'remote.git')
        sh(['git', 'init', '--quiet', '--bare', remote])
        repo = os.path.join(tmp, 'repo')
        sh(['git', 'init', '--quiet', repo])
        git_identity(repo)
        os.makedirs(os.path.join(repo, 'tools', 'fullsuite'))
        open(os.path.join(repo, 'a.txt'), 'w').write('x')
        sh(['git', 'add', '-A'], cwd=repo)
        sh(['git', 'commit', '--quiet', '-m', 'one'], cwd=repo)
        sh(['git', 'branch', '-M', 'main'], cwd=repo)
        sh(['git', 'remote', 'add', 'origin', remote], cwd=repo)
        sh(['git', 'push', '--quiet', 'origin', 'main'], cwd=repo)
        sh(['git', 'fetch', '--quiet', 'origin'], cwd=repo)
        t = os.path.join(tmp, 'tail.log')
        open(t, 'w').write('\n'.join(str(i) for i in range(100)) + '\n')
        keep_tail(t, 5)
        check(open(t).read().split() == ['95', '96', '97', '98', '99'], 'keep_tail keeps the last lines (it once emptied the file)')
        check(run_prefix('2026-12-10-fix-threads-pairs-1', 1) != run_prefix('2026-12-10-fix-threads-pairs-2', 1) and run_prefix('a-job-1', 1) != run_prefix('a-job-1', 2), 'run prefixes differ per job and per attempt')
        # validation
        check(job_problems({'id': 'ok-1', 'scenarios': ['a', 'b']}) == [], 'a plain job is accepted')
        check(job_problems({'id': 'x'}) != [], 'a short id is refused')
        check(job_problems({'id': 'abc', 'scenarios': ['a b']}) != [], 'a scenario name with a space is refused')
        check(job_problems({'id': 'abc', 'scenarios': ['a'], 'env': {'KC_MAX_COPIES': '9'}}) != [], 'a job cannot raise the copy cap')
        check(job_problems({'id': 'abc', 'scenarios': ['a'], 'env': {'PATH': 'x'}}) != [], 'a job cannot set non-KC environment')
        check(job_problems({'id': 'abc', 'kind': 'suite', 'bring_back': ['(']}) != [], 'a bad regex is refused')
        check(job_problems({'id': 'abc', 'kind': 'suite', 'scenarios': ['x']}) != [], 'scenarios on a suite job are refused')
        check(job_problems({'id': 'abc', 'kind': 'scenarios', 'scenarios': ['x']}) == [], 'scenarios on a scenarios job are fine')
        # submit from the "cloud", two jobs, order by priority then id
        for jid, pr in (('2026-12-10-b', 0), ('2026-12-10-a', 0), ('2026-12-10-z', 5)):
            ns = argparse.Namespace(id=jid, title='t', kind=None, scenarios='s1,s2', ref=None, table=None, priority=pr, prelude=None, after=None,
                                    min_sha_after=None, bring_back=['Story flag'], done_tsv=None, force=False, env=None, repo=remote, minutes=None, size=None, options=None)
            check(cmd_submit(ns) == 0, 'submit %s' % jid)
        ns.id = '2026-12-10-b'
        check(cmd_submit(ns) == 2, 'a second job with the same id is refused')
        # a fake fullsuite and build
        fake = os.path.join(tmp, 'fake-fullsuite.py')
        open(fake, 'w').write(
            "import os,sys\n"
            "out=os.environ['KC_LOCAL']+'/'+os.environ['KC_OUT']; os.makedirs(out,exist_ok=True)\n"
            "if '--plan' in sys.argv: print('plan: '+os.environ.get('KC_ONLY','')); sys.exit(0)\n"
            "only=[x for x in (os.environ.get('KC_ONLY','') or os.environ.get('KC_BUILD','')).split(',') if x]\n"
            "open(os.environ['KC_LOCAL']+'/calls.txt','a').write(os.environ.get('KC_ONLY','')+'|'+os.environ.get('KC_TABLE','')+('|'+os.environ['KC_BUILD']+'|'+os.environ.get('KC_TIER','') if os.environ.get('KC_BUILD') else '')+'\\n')\n"
            "open(out+'/done.tsv','w').write(''.join('%s\\t%s\\n'%(s,'FAIL' if s=='s2' else 'PASS') for s in only if s!='zero-run'))\n"
            "open(out+'/s1.out','w').write('line\\nStory flag AlarmFlag +1\\n'+('FAIL here\\n' if 's2' in only else ''))\n"
            "open(out+'/summary.md','w').write('# s\\n'); open(out+'/finished.txt','w').write('done\\n')\n")
        cfg = {'repo': repo, 'python': sys.executable, 'fullsuiteScript': fake, 'buildCmd': 'mkdir -p bin/mcs && echo dll > bin/mcs/KingmakerCoop.dll',
               'bash': 'bash', 'fastPoll': True, 'minFreeGB': 0, 'pollSeconds': 0}
        cfg = load_config_dict(cfg)
        r = Runner(cfg)
        os.makedirs(os.path.join(cfg['_local']), exist_ok=True)
        open(os.path.join(cfg['_local'], 'test-history.tsv'), 'w').write('2026-12-10T00:00:00\torigin/main\ts1\tPASS\tx\n')
        open(os.path.join(r.pq, 'HOLD'), 'w').write('hold')
        r.sync()
        check(r.hold_reason() is not None, 'the local HOLD file holds the queue')
        os.remove(os.path.join(r.pq, 'HOLD'))
        r.sync()
        ready, waiting, _ = pending_jobs(r.ex)
        check([j['id'] for j in ready] == ['2026-12-10-z', '2026-12-10-a', '2026-12-10-b'], 'priority first, then id')
        r.loop(once=True)
        r.loop(once=True)
        r.loop(once=True)
        ex2 = ex_clone(remote)
        check(result_state(ex2, '2026-12-10-z') == 'FAIL', 'a failing scenario makes the job FAIL')
        check(os.path.exists(os.path.join(ex2, 'results', '2026-12-10-a', 'done.tsv')), 'done.tsv is pushed')
        bb = open(os.path.join(ex2, 'results', '2026-12-10-a', 'bring-back.txt')).read()
        check('Story flag AlarmFlag' in bb, 'the lines to bring back are pushed')
        check(os.path.exists(os.path.join(ex2, 'results', '2026-12-10-a', 'chunks', 's1.out')), 'a failing chunk output is pushed')
        check(os.path.exists(os.path.join(ex2, 'history', 'test-history.tsv')), 'the pass history is pushed')
        # a hung chunk: its .out has no FAIL line, only done.tsv says so (nightly 2026-12-13); a chunk with no .out at all
        hd = os.path.join(tmp, 'hung-out')
        os.makedirs(hd)
        open(os.path.join(hd, 'done.tsv'), 'w').write('a\tPASS\tq1\t1/0/0\nb\tHUNG-OR-CRASHED\tq2\t7/1/0\nc\tFAIL\tq3\t1/1/0\n')
        for c in ('q1', 'q2'): open(os.path.join(hd, c + '.out'), 'w').write('booted 2\nalive 2\n')
        check(collect_chunks(hd, os.path.join(hd, 'res')) == ['q2.out', 'q3.missing'], 'a hung chunk is brought back, a missing one noted')
        check(pending_jobs(ex2)[1] == [], 'no job is left pending')
        st = json.load(open(os.path.join(ex2, 'status.json')))
        check(st['state'] == 'idle' and st['recent'], 'status.json says idle with the recent jobs')
        # crash recovery: a job marked running is retried once, then abandoned
        ns.id = '2026-12-10-c'
        cmd_submit(ns)
        write_json(r.state_file, {'current': '2026-12-10-c', 'attempt': 1, 'attempts': {'2026-12-10-c': 1}})
        r.recover()
        r.sync()
        r.loop(once=True)
        check(result_state(ex_clone(remote), '2026-12-10-c') in ('PASS', 'FAIL'), 'an interrupted job is run again')
        ns.id = '2026-12-10-d'
        cmd_submit(ns)
        write_json(r.state_file, {'current': None, 'interrupted': '2026-12-10-d', 'attempts': {'2026-12-10-d': 2}})
        r.sync()
        r.loop(once=True)
        check(result_state(ex_clone(remote), '2026-12-10-d') == 'ABANDONED', 'a job interrupted past maxAttempts is abandoned')
        lg = os.path.join(tmp, 'copylogs'); os.makedirs(lg)
        old_l, new_l = os.path.join(lg, 'old.log'), os.path.join(lg, 'new.log')
        open(old_l, 'w').write('standing position allowance old\n'); os.utime(old_l, (1, 1))
        r.job_t0 = time.time() - 5
        open(new_l, 'w').write('standing position allowance new\n')
        r.cfg['logGlobs'] = [os.path.join(lg, '*.log')]
        rd, od = os.path.join(tmp, 'rd'), os.path.join(tmp, 'od'); os.makedirs(rd); os.makedirs(od)
        open(os.path.join(od, 'x.log'), 'w').write('x\n')
        r.collect({'bring_back': ['standing position allowance']}, od, rd, os.path.join(od, 'x.log'))
        bbt = open(os.path.join(rd, 'bring-back.txt')).read()
        check('allowance new' in bbt and 'allowance old' not in bbt, 'logGlobs: only the copies logs written during the job are scanned')
        # round 9 (2026-12-16): a long host log kept only its first 60 lines; the failure is near the end
        open(new_l, 'w').write(''.join('standing position allowance n%d\n' % i for i in range(500)))
        r.collect({'bring_back': ['standing position allowance']}, od, rd, os.path.join(od, 'x.log'))
        bbt = open(os.path.join(rd, 'bring-back.txt')).read()
        check('allowance n0\n' in bbt and 'allowance n499\n' in bbt and 'allowance n100\n' not in bbt and 'matching lines between' in bbt,
              'bring-back keeps the first and the last matching lines of each file, and says how many were cut')
        check(head_and_tail(list('abc'), 1, 1) == ['a', '(cut: 1 matching lines between the first 1 and the last 1 of this file)', 'c'] and head_and_tail(list('ab'), 1, 1) == ['a', 'b'],
              'head_and_tail')
        r.cfg['logGlobs'] = []
        # a soak job: a fake tablerun writes the result; the fake report script passes
        fakesoak = os.path.join(tmp, 'fake-soak.py')
        open(fakesoak, 'w').write("import os\nd=os.environ['PCQ_SOAK_ID']\nL=os.environ['PCQ_LOCAL']\nos.makedirs(L+'/autotest',exist_ok=True)\nopen(L+'/autotest/result-'+d+'.txt','w').write('SOAK ok\\n')\nopen(L+'/autotest/soak-progress-'+d+'.txt','w').write('SOAK-MIN side=host m=1 t=60 mod.worst_play_ms=2\\n')\nprint('soak ran')\n")
        open(os.path.join(lg, 'coop-soak.log'), 'w').write("Co-op: handling Game 'x' took 24500 ms (said once a minute per kind)\nnothing here\n")
        r.cfg['logGlobs'] = [os.path.join(lg, 'coop-soak.log')]
        os.makedirs(os.path.join(repo, 'tools'), exist_ok=True)
        open(os.path.join(repo, 'tools', 'soak-report.py'), 'w').write("import sys\nprint('report of', sys.argv[1])\n")
        sh(['git', 'add', '-A'], cwd=repo); sh(['git', 'commit', '--quiet', '-m', 'soak report'], cwd=repo)
        sh(['git', 'push', '--quiet', 'origin', 'main'], cwd=repo); sh(['git', 'fetch', '--quiet', 'origin'], cwd=repo)
        r.cfg['soakCmd'] = [sys.executable, fakesoak]
        os.environ['PCQ_LOCAL'] = cfg['_local']
        sns = argparse.Namespace(**vars(ns))
        sns.id, sns.kind, sns.scenarios, sns.after, sns.minutes, sns.size, sns.options = '2026-12-11-soak', 'soak', None, None, 60, 4, 'seed 1 guard go-on'
        check(cmd_submit(sns) == 0, 'submit a soak job')
        sns.id, sns.minutes = '2026-12-11-soak-bad', 5
        check(cmd_submit(sns) == 2, 'a soak of 5 minutes is refused')
        r.sync()
        r.loop(once=True)
        ex3 = ex_clone(remote)
        check(result_state(ex3, '2026-12-11-soak') == 'PASS', 'a soak job runs through the soak command and its report')
        check(os.path.exists(os.path.join(ex3, 'results', '2026-12-11-soak', 'soak-report.txt')), 'the soak report is pushed')
        sdir = os.path.join(ex3, 'results', '2026-12-11-soak')
        progs = glob.glob(os.path.join(sdir, 'soak-progress-*.txt'))
        check(len(progs) == 1 and 'mod.worst_play_ms' in open(progs[0]).read(), 'the soak progress file (per-minute samples) is pushed')
        sbb = open(os.path.join(sdir, 'soak-bring-back.txt')).read() if os.path.exists(os.path.join(sdir, 'soak-bring-back.txt')) else ''
        check('took 24500 ms' in sbb and 'nothing here' not in sbb, 'the copies\' slow-message lines come back in soak-bring-back.txt: ' + sbb[:200])
        r.cfg['logGlobs'] = []
        # batches (2026-12-13): ready scenario jobs with the same ref/table/prelude/env share one run and one build
        calls = os.path.join(cfg['_local'], 'calls.txt')
        if os.path.exists(calls):
            os.remove(calls)
        for jid, sc, extra in (('2026-12-12-b1', 's1', {}), ('2026-12-12-b2', 's2,s1', {}), ('2026-12-12-b3', 's3', {'min_sha_after': 'deadbeef'}),
                               ('2026-12-12-b4', 's1', {'table': 4})):
            bns = argparse.Namespace(**vars(ns))
            bns.id, bns.scenarios, bns.after, bns.kind, bns.minutes, bns.size, bns.options, bns.priority = jid, sc, None, None, None, None, None, 9
            bns.table, bns.min_sha_after = extra.get('table'), extra.get('min_sha_after')
            check(cmd_submit(bns) == 0, 'submit batch job %s' % jid)
        r.sync()
        ready = pending_jobs(r.ex)[0]
        check([j['id'] for j in r.batch_for(ready[0], ready)] == ['2026-12-12-b1', '2026-12-12-b2', '2026-12-12-b3'], 'batch: same ref and table merge; a table job does not')
        r.loop(once=True)
        ex4 = ex_clone(remote)
        cl = open(calls).read().split()
        check(cl == ['s1,s2|'], 'batch: one fullsuite run with the union of the scenarios, each once (%s)' % cl)
        check(result_state(ex4, '2026-12-12-b1') == 'PASS' and result_state(ex4, '2026-12-12-b2') == 'FAIL', 'batch: each job gets its state from its own scenarios')
        check(result_state(ex4, '2026-12-12-b3') == 'RED', 'batch: a job whose min_sha_after is missing is refused alone')
        d1 = open(os.path.join(ex4, 'results', '2026-12-12-b1', 'done.tsv')).read()
        check(d1.split() == ['s1', 'PASS'], 'batch: done.tsv is cut to the job\'s own scenarios (%r)' % d1)
        check(json.load(open(os.path.join(ex4, 'results', '2026-12-12-b2', 'RESULT.json'))).get('batch') == ['2026-12-12-b1', '2026-12-12-b2', '2026-12-12-b3'], 'batch: RESULT.json names the batch')
        check(os.path.exists(os.path.join(ex4, 'results', '2026-12-12-b2', 'bring-back.txt')), 'batch: the other jobs get the shared files')
        check('reused the build' in open(os.path.join(ex4, 'results', '2026-12-12-b1', 'build.log')).read(), 'build: the same commit is not built again')
        r.sync()
        r.loop(once=True)
        cl = open(calls).read().split()
        check(cl[-1:] == ['s1|4'] and result_state(ex_clone(remote), '2026-12-12-b4') == 'PASS', 'batch: the table job runs on its own afterwards (%s)' % cl)
        # fixtures (2026-12-15, job 2026-12-15-build-fixtures ran 0 scenarios as kind scenarios): builds go to fullsuite as KC_BUILD
        fns = argparse.Namespace(**vars(ns))
        fns.id, fns.kind, fns.scenarios, fns.after, fns.table, fns.min_sha_after, fns.priority = '2026-12-15-fx', 'scenarios', 'build-dungeon-stage,build-ch4-rage', None, None, None, 9
        check(cmd_submit(fns) == 2, 'a scenarios job naming build-* recipes is refused, pointing at --kind fixtures')
        check(job_problems({'id': 'abc', 'kind': 'fixtures'}) != [], 'a fixtures job needs names')
        fns.kind = 'fixtures'
        check(cmd_submit(fns) == 0, 'a fixtures job is accepted')
        r.sync()
        check([j['id'] for j in r.batch_for(pending_jobs(r.ex)[0][0], pending_jobs(r.ex)[0])] == ['2026-12-15-fx'], 'a fixtures job is never batched')
        r.loop(once=True)
        cl = open(calls).read().split()
        check(cl[-1:] == ['||build-dungeon-stage,build-ch4-rage|full'] and result_state(ex_clone(remote), '2026-12-15-fx') == 'PASS',
              'fixtures: fullsuite gets KC_BUILD with the names, no KC_ONLY, the full tier (%s)' % cl)
        # 2026-12-16: fixtures without a build-* name is refused; a named job that ran 0 scenarios is FAIL, never PASS
        fns.id, fns.scenarios = '2026-12-16-nofx', 'dlc2-hire-4,sr-wait'
        check(cmd_submit(fns) == 2, 'a fixtures job with no build-* name is refused')
        check(job_problems({'id': 'abc', 'kind': 'fixtures', 'scenarios': ['x']}) != [] and job_problems({'id': 'abc', 'kind': 'fixtures', 'scenarios': ['build-x']}) == [], 'fixtures: build-* needed, accepted with one')
        fns.id, fns.kind, fns.scenarios = '2026-12-16-zero', 'scenarios', 'zero-run'
        check(cmd_submit(fns) == 0, 'zero-run job is accepted')
        r.sync()
        r.loop(once=True)
        check(result_state(ex_clone(remote), '2026-12-16-zero') == 'FAIL', 'a scenarios job that ran 0 scenarios is FAIL, not PASS')
        # a job whose `after` is not finished waits; control/cancel works
        ns.id, ns.after = '2026-12-10-e', '2026-12-10-nope'
        cmd_submit(ns)
        r.sync()
        check(pending_jobs(r.ex)[0] == [] and len(pending_jobs(r.ex)[1]) == 1, 'a job waits for the jobs it names in after')
        check('PC test queue: idle' in render_status({'state': 'idle'}), 'status.md renders')
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    print('pcqueue selftest: %s' % ('ok' if not fails else '%d failed' % len(fails)))
    return 1 if fails else 0


def load_config_dict(c):
    c = dict(c)
    c.setdefault('python', 'python'); c.setdefault('remote', 'origin'); c.setdefault('maxCopies', 4); c.setdefault('maxAttempts', 2)
    c.setdefault('gameProcessName', 'Kingmaker'); c.setdefault('pollSeconds', 60); c.setdefault('minFreeGB', 20); c.setdefault('fullsuiteEnv', {})
    c['_local'] = os.path.join(c['repo'], 'local'); c['_pq'] = os.path.join(c['_local'], 'pcqueue')
    return c


def main():
    if '--selftest' in sys.argv:
        return selftest()
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest='cmd', required=True)
    for n in ('run', 'check', 'release', 'hold'):
        p = sub.add_parser(n)
        p.add_argument('--config', default=os.path.join(DEFAULT_ROOT, 'local', 'pcqueue', 'config.json'))
        p.add_argument('--once', action='store_true')
    p = sub.add_parser('submit')
    p.add_argument('--id', required=True); p.add_argument('--title'); p.add_argument('--kind'); p.add_argument('--scenarios')
    p.add_argument('--ref'); p.add_argument('--table', type=int); p.add_argument('--priority', type=int); p.add_argument('--prelude')
    p.add_argument('--after'); p.add_argument('--min-sha-after', dest='min_sha_after'); p.add_argument('--bring-back', action='append', dest='bring_back')
    p.add_argument('--done-tsv', dest='done_tsv'); p.add_argument('--force', action='store_true'); p.add_argument('--env', action='append')
    p.add_argument('--minutes', type=int); p.add_argument('--size', type=int); p.add_argument('--options')
    p.add_argument('--repo')
    for n in ('status', 'results'):
        p = sub.add_parser(n)
        p.add_argument('--repo')
        if n == 'results':
            p.add_argument('id', nargs='?')
    a = ap.parse_args()
    if a.cmd == 'submit':
        return cmd_submit(a)
    if a.cmd == 'status':
        return cmd_status(a)
    if a.cmd == 'results':
        return cmd_results(a)
    cfg = load_config(a.config)
    if a.cmd == 'check':
        return cmd_check(cfg)
    if a.cmd in ('release', 'hold'):
        h = os.path.join(cfg['_pq'], 'HOLD')
        if a.cmd == 'release':
            if os.path.exists(h):
                os.remove(h)
            print('released: the runner starts the next job when no other game copy is running')
        else:
            os.makedirs(cfg['_pq'], exist_ok=True)
            open(h, 'w').write('held %s\n' % now())
            print('held: the runner finishes nothing new until released')
        return 0
    Runner(cfg).loop(once=a.once)
    return 0


if __name__ == '__main__':
    sys.exit(main())
