const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs/promises');
const {request} = require(process.env.VL_PLAYWRIGHT || 'playwright');
const {nextWebCode} = require('./mailpit.cjs');

const root = process.env.VL_FORUM_URL || 'http://127.0.0.1:18426';
const password = process.env.VL_FORUM_DEMO_PASSWORD;
const secret = process.env.VL_FORUM_DEMO_TOTP;
const locale = '/en/forum';

function otp() {
    const bytes = [...secret].map(c => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c).toString(2).padStart(5, '0')).join('').match(/.{8}/g);
    const counter = Buffer.alloc(8);
    counter.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
    const hash = crypto.createHmac('sha1', Buffer.from(bytes.map(value => parseInt(value, 2)))).update(counter).digest();
    return String((hash.readUInt32BE(hash.at(-1) & 15) & 0x7fffffff) % 1000000).padStart(6, '0');
}

async function session(handle, staff = false) {
    const client = await request.newContext({baseURL: root});
    const address = handle + '@forum.example.test';
    const readCode = await nextWebCode(address);
    const login = staff ? '/admin/login?lang=en' : '/account/login?lang=en';
    const form = await (await client.get(login)).text();
    const token = form.match(/name="_token" value="([^"]+)"/)[1];
    const response = await client.post(login, {maxRedirects: 0, headers: {Referer: root + login}, form: {
        _token: token, email: address, password, ...(staff ? {otp: otp()} : {}),
    }});
    assert.equal(response.status(), 302, 'Demo login for '+handle);
    const challenge = '/account/login/code';
    const page = await (await client.get(challenge)).text();
    const confirmed = await client.post(challenge, {maxRedirects: 0, headers: {Referer: root + challenge}, form: {
        _token: page.match(/name="_token" value="([^"]+)"/)[1], code: await readCode(),
    }});
    assert.equal(confirmed.status(), 302, 'Email confirmation for '+handle);
    const signedIn = await client.get(staff ? '/admin/forum?lang=en' : locale + '/me');
    assert.equal(signedIn.status(), 200, 'Signed-in session for '+handle);
    const signedPage = await signedIn.text();
    const csrf = signedPage.match(/data-csrf="([^"]+)"/)[1];
    return {
        async send(method, url, data, includeCsrf = true) {
            const result = await client.fetch(url, {method, data, headers: {
                Accept: 'application/json', ...(includeCsrf ? {'X-CSRF-TOKEN': csrf} : {}),
            }});
            return {status: result.status(), body: await result.json()};
        },
        async reputation(username) {
            const profile = await (await client.get(locale + '/u/' + username)).text();
            return Number(profile.match(/Reputation\s+(-?\d+)/)[1]);
        },
        close: () => client.dispose(),
    };
}

async function main() {
    assert.ok(password && secret, 'Set the demo environment.');
    const [author, voterA, modA, modB] = await Promise.all([
        session('engineer_demo'), session('driver_demo'),
        session('moderator_demo', true), session('reviewer_demo', true),
    ]);
    const voterB = await session('driver_demo');
    try {
        const key = () => crypto.randomUUID();
        const poll = await author.send('POST', locale + '/topics', {
            operation: key(), category: 'ideas', kind: 'poll', language: 'en', title: 'Concurrent poll qualification',
            body: 'Synthetic question and alternatives for simultaneous decisions.',
            question: 'Which route should the fixture select?', options: ['Rail', 'Road'], duration: 1,
        });
        assert.equal(poll.status, 200);
        const id = poll.body.topic_id;
        const topic = locale + '/t/' + id;
        const submit = await author.send('POST', topic + '/poll/submit', {operation: key(), expected_revision: 1});
        assert.equal(submit.status, 200);
        const decisions = await Promise.all([modA, modB].map(mod => mod.send('POST', '/admin/forum/polls/' + id + '/decision',
            {operation: key(), expected_revision: 2, decision: 'approve'})));
        assert.deepEqual(decisions.map(x => x.status).sort(), [200, 409]);
        const missingCsrf = await voterA.send('PUT', topic + '/vote', {option: 1}, false);
        assert.equal(missingCsrf.status, 419);
        const voterView = await voterA.send('DELETE', topic + '/vote');
        assert.equal(voterView.status, 200);
        const ids = voterView.body.options.map(option => option.id);
        const votes = await Promise.all([voterA, voterB].map((client, index) => client.send('PUT', topic + '/vote', {option: ids[index]})));
        assert.deepEqual(votes.map(x => [x.status, x.body.total]), [[200, 1], [200, 1]]);

        const first = await author.send('POST', topic + '/posts', {operation: key(), body: 'First concurrent reward candidate.'});
        const second = await author.send('POST', topic + '/posts', {operation: key(), body: 'Second concurrent reward candidate.'});
        assert.equal(first.status, 200);
        assert.equal(second.status, 200);
        const before = await author.reputation('engineer_demo');
        const reactions = await Promise.all([voterA, voterB].map((client, index) => {
            const post = [first, second][index].body.post_id;
            return client.send('PUT', locale + '/post/' + post + '/reaction', {reaction: 'solution', operation: key()});
        }));
        assert.deepEqual(reactions.map(x => x.status), [200, 200]);
        const earned = (await author.reputation('engineer_demo')) - before;
        assert.equal(earned, 5);
        await fs.writeFile(process.env.VL_FORUM_RACE_REPORT || 'forum-races.json', JSON.stringify({
            approval_statuses: [200, 409], csrf_missing_status: 419, concurrent_vote_totals: [1, 1], two_reactions: 2,
            reputation_points: earned, connections: 5,
        }, null, 2) + '\n');
    } finally {
        await Promise.all([author, voterA, voterB, modA, modB].map(client => client.close()));
    }
}

main().catch(error => {
    process.stderr.write(error.message.replaceAll(root, '[local portal]') + '\n');
    process.exitCode = 1;
});
