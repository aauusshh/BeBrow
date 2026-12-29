"""Compares what a connected app was given (*.app.txt) with the text that the browser shows (*.shown.json), word by word.

    python3 compare.py FOLDER [--all]        after ConnectScenes --real=sites.txt --out=FOLDER

For each site: how many words can be seen, how many of them are missing, and where. Words that a person cannot see, such as
labels for screen readers, are counted apart with the reason. What the app gets on top (names of pictures, states) is counted too."""
import glob, json, os, re, subprocess, sys, tempfile, unicodedata, collections

INVISIBLE = re.compile('[\u00ad\u034f\u061c\u200b-\u200f\u202a-\u202e\u2060-\u2064\u2066-\u206f\ufe00-\ufe0f\ufeff]')


def words(t):
    out, w = [], ''
    for c in INVISIBLE.sub('', t) + ' ':
        if c.isalnum() or unicodedata.category(c) in ('Mn', 'Mc'): w += c.lower()
        else:
            if w: out.append(w)
            w = ''
    return out


def missing(shown, got):
    """Positions in shown that got lacks, in order."""
    with tempfile.TemporaryDirectory() as d:
        a, b = os.path.join(d, 'a'), os.path.join(d, 'b')
        open(a, 'w').write('\n'.join(shown) + '\n'); open(b, 'w').write('\n'.join(got) + '\n')
        r = subprocess.run(['diff', '-d', '--speed-large-files', a, b] if len(shown) + len(got) > 60000 else ['diff', '-d', a, b], capture_output=True, text=True).stdout
    gone, more = [], 0
    for l in r.split('\n'):
        m = re.match(r'^(\d+)(?:,(\d+))?([acd])(\d+)(?:,(\d+))?$', l)
        if not m: continue
        x, y = int(m[1]), int(m[2] or m[1])
        if m[3] in 'cd': gone += range(x - 1, y)
        if m[3] in 'ca': more += int(m[5] or m[4]) - int(m[4]) + 1
    return gone, more


def main():
    folder, every = sys.argv[1], '--all' in sys.argv
    total = collections.Counter()
    for f in sorted(glob.glob(os.path.join(folder, '*.shown.json'))):
        name = f[:-len('.shown.json')]
        try: d = json.load(open(f))
        except ValueError: print(os.path.basename(name), 'was not read'); continue
        got = re.sub(r'(?<=\w)\^(?=[-−+]?\d)', '', open(name + '.app.txt').read().split('\n', 1)[-1])  # km^2 stands for a small 2 above the line
        text, unseen, why = [], collections.Counter(), []
        for n in d['nodes']:
            if 'w' not in n: text.append(('\n', '')); continue
            if n['w']: unseen[n['w']] += len(words(n['t']))
            text.append((n['t'], n['w'] and 'unseen' or n['in']))
        joined, where = '', []
        for t, w in text:
            if w == 'unseen': joined += ' '; where += [''] ; continue
            joined += t; where += [w] * len(t)
        # A word may be put together from several nodes.
        shown, places, w, start = [], [], '', 0
        for i, c in enumerate(joined + ' '):
            if INVISIBLE.match(c): continue
            if c.isalnum() or unicodedata.category(c) in ('Mn', 'Mc'):
                if not w: start = i
                w += c.lower()
            elif w: shown.append(w); places.append(start); w = ''
        have = words(got)
        gone, more = missing(shown, have)
        # Text that only stands elsewhere is not missing.
        left, bag = [], collections.Counter(have); bag.subtract(collections.Counter(shown))
        lack = collections.Counter({k: -v for k, v in bag.items() if v < 0})
        for g in (g for g in gone if g < len(shown)):
            if lack[shown[g]] > 0: lack[shown[g]] -= 1; left.append(g)
        moved = len(gone) - len(left)
        # “display¹” may be one word here and two there. It counts as said when its letters stand between the same neighbours.
        run, solid, groups = ''.join(have), [], []
        for g in left:
            if groups and g - groups[-1][-1] == 1: groups[-1].append(g)
            else: groups.append([g])
        for g in groups:
            word, before, after = (''.join(shown[a:b]) for a, b in ((g[0], g[-1] + 1), (max(0, g[0] - 1), g[-1] + 1), (g[0], g[-1] + 2)))
            if before not in run and after not in run and not (len(word) > 11 and word in run): solid += g
        left = solid
        controls = [c for c in d['controls']]
        listed = len(re.findall(r'\[(?:\d+ )?[^\]]*\]', got))
        lost = []
        low = ' ' + ' '.join(have) + ' '
        for c in controls:
            n = ' '.join(words(c['name']))
            if c['known'] is False or (c['known'] is None and n and f' {n} ' not in low): lost.append(c)
        print(f"{os.path.basename(name):<60} shown {len(shown):>6}  missing {len(left):>5}  moved {moved:>5}  extra {more:>5}  unseen {sum(unseen.values()):>5}  controls {len(controls):>4}, not listed {len(lost)}  frames {len(d['frames'])}")
        total['shown'] += len(shown); total['missing'] += len(left); total['sites'] += 1; total['whole'] += not left; total['controls'] += len(controls); total['lost'] += len(lost)
        groups = []
        for g in left:
            if groups and g - groups[-1][-1] <= 2: groups[-1].append(g)
            else: groups.append([g])
        for g in groups if every else groups[:12]:
            a, b = g[0], g[-1]
            print('     ', ' '.join(shown[max(0, a - 4):a]), '>>', ' '.join(shown[a:b + 1])[:160], '<<', ' '.join(shown[b + 1:b + 4]), '   in', where[places[a]])
        if not every and len(groups) > 12: print('      …and', len(groups) - 12, 'more places')
        for c in lost if every else lost[:6]: print('      control:', c['tag'], c['type'], c['name'][:90], c['state'])
        if unseen and every: print('      not to be seen:', dict(unseen))
    print(dict(total))


main()
