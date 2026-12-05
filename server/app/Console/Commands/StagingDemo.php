<?php

namespace App\Console\Commands;

use App\Forum\ForumAccess;
use App\Forum\ForumCatalog;
use App\Forum\ForumChanges;
use App\Forum\ForumPolls;
use App\Leaderboard\Leaderboard;
use App\Models\User;
use Illuminate\Console\Command;
use Illuminate\Support\Collection;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Hash;
use Illuminate\Support\Str;
use Ramsey\Uuid\Uuid;

final class StagingDemo extends Command
{
    protected $signature = 'staging:demo {player : Email of the participating staging test player}
        {--reviewer= : Email of a staging test forum moderator or administrator}';
    protected $description = 'Подготовить демонстрационные профили, зачёты, статистику и обсуждения на закрытом стенде';

    private const PREFIX = 'vl_demo_';
    private const VALIDATOR = 'staging-demo:leaderboard-replay4-v1';
    private const EMOJI = ['🚂', '🚚', '⚙️', '🏭', '🛠️', '🧑‍🔧', '📦', '🚦'];

    public function handle(Leaderboard $board, ForumCatalog $catalog, ForumChanges $forum, ForumPolls $polls): int
    {
        if (! app()->environment('staging') || ! config('portal.closed_test_downloads') ||
            ! Leaderboard::enabled() || ! config('online.features.statistics') ||
            ! config('online.features.forum_write')) {
            $this->error('Требуется закрытый стенд с рейтингом, статистикой и записью на форум.');

            return self::FAILURE;
        }
        $email = $this->argument('player');
        $player = preg_match('/^[a-z0-9._+-]+@example\.test$/D', $email)
            ? User::whereEmail($email)->whereRole('player')->whereNotNull('email_verified_at')->whereNull('closed_at')->first()
            : null;
        if (! $player || ! DB::table('profiles')->where('user_id', $player->id)->exists()) {
            $this->error('Нужен подтверждённый тестовый игрок с профилем.');

            return self::FAILURE;
        }
        $staffEmail = $this->option('reviewer');
        $reviewer = $staffEmail && str_ends_with($staffEmail, '@example.test')
            ? User::whereEmail($staffEmail)->first() : null;
        if ($staffEmail && (! $reviewer || ! ForumAccess::staff($reviewer, 'ideas'))) {
            $this->error('У рецензента должны быть права модерации раздела идей.');

            return self::FAILURE;
        }
        $runs = collect(json_decode(stream_get_contents(STDIN), true, flags: JSON_THROW_ON_ERROR))->keyBy('challengeId');
        $challenges = DB::table('leaderboard_challenges as c')->join('leaderboard_boards as b', 'b.id', '=', 'c.board_id')
            ->where('b.active', true)->select('c.*', 'b.day_ticks', 'b.difficulty')->orderBy('c.id')->get();
        if ($runs->count() !== 18 || $challenges->count() !== 18) {
            $this->error('Требуются 18 эталонных результатов для действующего каталога.');

            return self::FAILURE;
        }
        foreach ($challenges as $challenge) {
            $run = $runs->get($challenge->id);
            if (($run['validator'] ?? null) !== 'leaderboard-replay4-v1' || $run['won'] !== true ||
                $run['seed'] !== (int) $challenge->seed || $run['product'] !== $challenge->product ||
                $run['terminalTick'] <= 0 || $run['terminalTick'] > $challenge->deadline_ticks ||
                $run['delivered'] < $challenge->quantity || $run['revenue'] < 0 ||
                ! preg_match('/^[a-f0-9]{64}$/D', $run['finalHash'])) {
                $this->error('Эталон расходится с каталогом зачёта.');

                return self::FAILURE;
            }
        }
        $catalog->initialize();
        $counts = DB::transaction(function () use ($board, $forum, $polls, $player, $reviewer, $challenges, $runs) {
            DB::statement("SELECT pg_advisory_xact_lock(hashtext('vector-logistics-staging-demo'))");
            $people = [$player];
            $password = Hash::make(Str::random(64));
            for ($index = 1; $index <= 160; $index++) {
                $people[] = $this->demoPlayer($index, $password);
            }
            $attempts = 0;
            $statistics = 0;
            foreach ($people as $index => $user) {
                $this->consents($user->id, $index < 145, $index !== 0 && $index % 10 !== 0 && $index < 145);
                foreach ($challenges->groupBy('board_id') as $id => $items) {
                    if ($index >= 145) continue;
                    $wins = $index === 0 ? 3 : 1 + ($index + array_search($items[0]->difficulty, ['easy', 'normal', 'hard'], true)) % 6;
                    for ($offset = 0; $offset < $wins; $offset++) {
                        $challenge = $items[($index + $offset) % $items->count()];
                        $this->win($user->id, $challenge, $runs[$challenge->id]);
                        $attempts++;
                    }
                    $board->recalculate($id, $user->id);
                }
                $statistics += $this->statistics($user->id, $challenges, $runs, $index === 0 ? 72 : 8);
            }
            DB::table('profiles')->where('user_id', $player->id)->update([
                'profile_visibility' => 'players', 'statistics_visibility' => 'players', 'comment_access' => 'friends', 'searchable' => true,
            ]);
            $this->social($people);
            $votes = $this->discussions($people, $forum, $polls, $reviewer);

            return ['demoPlayers' => count($people) - 1, 'seededEntriesPerDifficulty' => 145,
                'fixtureWins' => $attempts, 'personalRuns' => $statistics, 'friendships' => 39,
                'pendingRequests' => 8, 'wallComments' => 40, 'forumTopics' => 24, 'forumReplies' => 144,
                'pendingPolls' => 1, 'publishedPolls' => (int) (bool) $reviewer, 'pollVotes' => $votes];
        }, 3);
        $this->line(json_encode($counts, JSON_THROW_ON_ERROR));

        return self::SUCCESS;
    }

    private function demoPlayer(int $index, string $password): User
    {
        $handle = self::PREFIX.sprintf('%03d', $index);
        $name = ['Северный рейс', 'Контейнерный двор', 'Горный узел', 'Тихий маршрут',
            'Ночной диспетчер', 'Atlantic Freight', 'Steel Junction', 'Pacific Terminal'][$index % 8];
        $name = 'Демо · '.$name.' '.self::EMOJI[$index % 8].' '.$index;
        $user = User::firstOrCreate(['email' => $handle.'@leaderboard.example.test'],
            ['name' => $name, 'password' => $password])->refresh();
        if ($user->role !== 'player' || $user->closed_at) throw new \RuntimeException('Зарезервированный демопрофиль занят.');
        if (! $user->email_verified_at) $user->forceFill(['email_verified_at' => now()])->save();
        $avatar = $index <= 48 ? $this->id('avatar', $handle) : null;
        DB::table('profiles')->insertOrIgnore(['user_id' => $user->id, 'id' => $this->id('profile', $handle),
            'handle' => $handle, 'display_name' => $name, 'avatar' => $index % 8, 'avatar_key' => $avatar,
            'bio' => 'Демонстрационный профиль закрытого стенда '.self::EMOJI[$index % 8],
            'about' => 'Планирую поставки между промышленными узлами и портом. Любимый режим — контракт с соперником. 🚛',
            'profile_visibility' => 'players', 'statistics_visibility' => $index % 17 === 0 ? 'friends' : 'players',
            'searchable' => true, 'comment_access' => 'friends']);
        if ($avatar && ! DB::table('profile_avatars')->where('user_id', $user->id)->exists()) {
            $image = imagecreatetruecolor(256, 256);
            $base = imagecolorallocate($image, 28 + $index * 17 % 88, 52 + $index * 31 % 100, 84 + $index * 23 % 92);
            $light = imagecolorallocate($image, 230, 235, 239);
            imagefill($image, 0, 0, $base);
            imagesetthickness($image, 9);
            imageellipse($image, 128, 128, 178, 178, $light);
            imagestring($image, 5, 113, 120, (string) $index, $light);
            ob_start();
            imagewebp($image, null, 85);
            DB::table('profile_avatars')->insert(['user_id' => $user->id, 'webp' => base64_encode(ob_get_clean())]);
        }

        return $user;
    }

    private function consents(int $user, bool $ranked, bool $guest): void
    {
        foreach (['leaderboard' => $ranked, Leaderboard::GUEST_CONSENT => $guest, 'statistics' => true] as $purpose => $granted) {
            DB::table('consents')->insertOrIgnore(['user_id' => $user, 'purpose' => $purpose, 'version' => 1,
                'granted' => $granted, 'changed_at' => now()]);
        }
    }

    private function win(int $user, object $challenge, array $run): void
    {
        $id = $this->id('win', $user.':'.$challenge->id);
        $when = now()->subDays($user % 14);
        DB::table('leaderboard_attempts')->insertOrIgnore(['id' => $id, 'user_id' => $user, 'challenge_id' => $challenge->id,
            'config_hash' => $challenge->config_hash, 'state' => 'verified_win', 'consent_version' => Leaderboard::CONSENT,
            'issued_at' => $when->copy()->subHour(), 'expires_at' => $when->copy()->addDays(6), 'accepted_at' => $when, 'checks' => 1]);
        DB::table('leaderboard_verified_runs')->insertOrIgnore(['attempt_id' => $id, 'won' => true, 'terminal_tick' => $run['terminalTick'],
            'product' => $run['product'], 'delivered' => $run['delivered'], 'revenue' => $run['revenue'],
            'final_hash' => $run['finalHash'], 'validator' => self::VALIDATOR, 'verified_at' => $when]);
    }

    private function statistics(int $user, Collection $challenges, Collection $runs, int $count): int
    {
        $rows = [];
        for ($index = 0; $index < $count; $index++) {
            $challenge = $challenges[($user + $index) % $challenges->count()];
            $data = $runs[$challenge->id];
            $when = now()->subDays(intdiv($index * 5, 4))->subMinutes($index * 17);
            $result = ['won', 'won', 'lost', 'unknown'][$index % 4];
            $mode = $index % 5 === 0 ? 'solo' : 'rival';
            $title = 'Демо · Контракт '.($index + 1).' '.self::EMOJI[$index % 8];
            $id = $this->id('summary', $user.':'.$index);
            $summary = json_encode(['runId' => $id, 'summaryVersion' => 1, 'consentVersion' => 1, 'ruleset' => 'm4.1',
                'mode' => $mode, 'result' => $result, 'presetId' => $challenge->preset_id, 'seed' => (int) $challenge->seed,
                'difficulty' => $challenge->difficulty, 'displayName' => $title, 'lastTick' => $data['terminalTick'],
                'dayTicks' => (int) $challenge->day_ticks, 'cash' => 175000 + $index * 3741,
                'finishedAt' => $when->toIso8601ZuluString(), 'deliveryRevenue' => $data['revenue'],
                'delivery' => [$data['product'] => $data['delivered'], 'Steel' => $index * 7]],
                JSON_THROW_ON_ERROR | JSON_UNESCAPED_UNICODE);
            $rows[] = ['user_id' => $user, 'run_id' => $id, 'fingerprint' => hash('sha256', $summary), 'summary' => $summary,
                'ruleset' => 'm4.1', 'preset_id' => $challenge->preset_id, 'mode' => $mode, 'result' => $result,
                'difficulty' => $challenge->difficulty, 'display_name' => $title, 'seed' => $challenge->seed,
                'last_tick' => $data['terminalTick'], 'day_ticks' => $challenge->day_ticks, 'cash' => 175000 + $index * 3741,
                'delivery_revenue' => $data['revenue'], 'finished_at' => $when, 'effective_at' => $when, 'received_at' => $when];
        }
        DB::table('run_summaries')->insertOrIgnore($rows);

        return count($rows);
    }

    private function social(array $people): void
    {
        $player = $people[0]->id;
        foreach (array_merge(range(1, 32), range(145, 151), range(152, 159)) as $index) {
            $friend = $people[$index]->id;
            DB::table('friendships')->insertOrIgnore(['low_id' => min($player, $friend), 'high_id' => max($player, $friend),
                'initiator_id' => $index % 2 ? $friend : $player, 'state' => $index < 152 ? 'accepted' : 'pending',
                'requested_at' => now()->subDays(3), 'changed_at' => now()->subDay()]);
        }
        foreach (range(1, 40) as $index) {
            $author = $people[$index % 32 + 1]->id;
            $wall = $index <= 24 ? $player : $people[1]->id;
            if ($wall !== $player && $author !== $wall) {
                DB::table('friendships')->insertOrIgnore(['low_id' => min($author, $wall), 'high_id' => max($author, $wall),
                    'initiator_id' => $author, 'state' => 'accepted', 'requested_at' => now()->subDays(3), 'changed_at' => now()->subDay()]);
            }
            $comment = ['wall_id' => $wall, 'author_id' => $author,
                'body' => 'Демо №'.$index.' · Хороший маршрут, сохранил схему для следующей поставки. '.self::EMOJI[$index % 8]];
            if (! DB::table('profile_comments')->where($comment)->exists()) {
                DB::table('profile_comments')->insert($comment + ['created_at' => now()->subHours($index * 3),
                    'updated_at' => now()->subHours($index * 3)]);
            }
        }
    }

    private function discussions(array $people, ForumChanges $forum, ForumPolls $polls, ?User $reviewer): int
    {
        $rules = DB::table('forum_rules_versions')->max('id');
        foreach (array_slice($people, 0, 32) as $user) {
            if (! DB::table('forum_profiles')->where('user_id', $user->id)->exists()) {
                $forum->saveProfile($user, ['handle' => DB::table('profiles')->where('user_id', $user->id)->value('handle'),
                    'display_name' => DB::table('profiles')->where('user_id', $user->id)->value('display_name')]);
            }
            DB::table('forum_rules_acceptances')->insertOrIgnore(['user_id' => $user->id, 'version' => $rules]);
        }
        $categories = ['transport', 'industry', 'contracts', 'help', 'general', 'ideas'];
        $ru = ['Грузовой терминал и развязка', 'Резерв для промышленной линии', 'График контрактных поставок',
            'Состав ждёт у платформы', 'Первая карта логиста', 'Где построить новый узел'];
        $en = ['Freight terminal and bypass', 'Keeping production supplied', 'Spacing contract deliveries',
            'Train waiting at the platform', 'The first logistics map', 'A new depot location'];
        for ($index = 0; $index < 24; $index++) {
            $language = $index % 2 === 0 ? 'ru' : 'en';
            $category = $index % 6;
            $topic = $forum->create($people[$index % 12], ['category' => $categories[$category], 'kind' => 'topic',
                'title' => ($language === 'ru' ? 'Демо · '.$ru[$category] : 'Demo · '.$en[$category]).' '.intdiv($index + 6, 6),
                'body' => $language === 'ru' ? 'Какие резервы и пути выбрать на этом участке? Делимся опытом. 🚂'
                    : 'Which lanes and buffers would you choose for this part of the map? 🚂',
                'language' => $language, 'operation' => $this->id('topic', (string) $index)]);
            for ($reply = 0; $reply < 6; $reply++) {
                $forum->reply($people[12 + ($index + $reply) % 20], $topic['topic_id'], ['reply_to' => $topic['post_id'],
                    'body' => ($language === 'ru' ? 'Вариант ' : 'Option ').($reply + 1).' · '.($language === 'ru'
                        ? 'Сначала проверим запас на складе и свободный путь к станции. ' : 'Check the depot stock and leave a clear route to the station. ')
                        .self::EMOJI[($reply + $index) % 8], 'operation' => $this->id('reply', $index.':'.$reply)]);
            }
        }
        $pollTemplate = ['category' => 'ideas', 'kind' => 'poll', 'language' => 'ru', 'body' => 'Выбираем демонстрационный сценарий.',
            'question' => 'Какой маршрут разобрать?', 'options' => ['Железная дорога', 'Порт', 'Подъезд к заводу'],
            'duration' => 14];
        $poll = $forum->create($people[1], $pollTemplate + [
            'title' => 'Демо · Следующий разбор маршрута', 'operation' => $this->id('poll', 'route')]);
        $polls->ownerChange($people[1], $poll['topic_id'], 'submit',
            ['expected_revision' => 1, 'operation' => $this->id('poll', 'submit')]);
        if (! $reviewer) return 0;
        $published = $forum->create($people[2], $pollTemplate + [
            'title' => 'Демо · Выбор маршрута на этой неделе', 'operation' => $this->id('poll', 'published')]);
        $id = $published['topic_id'];
        $polls->ownerChange($people[2], $id, 'submit',
            ['expected_revision' => 1, 'operation' => $this->id('poll', 'published-submit')]);
        $polls->decision($reviewer, $id, ['expected_revision' => 2, 'decision' => 'approve',
            'operation' => $this->id('poll', 'published-approve')]);
        if (DB::table('forum_votes')->where('poll_id', $id)->doesntExist() &&
            DB::table('forum_polls')->where('topic_id', $id)->where('closes_at', '>', now())->exists()) {
            $options = DB::table('forum_poll_options')->where('poll_id', $id)->orderBy('position')->pluck('id');
            foreach (array_slice($people, 0, 25) as $index => $user) {
                $polls->vote($user, $id, $options[$index % 5 > 2 ? $index % 3 : 0]);
            }
        }

        return DB::table('forum_votes')->where('poll_id', $id)->count();
    }

    private function id(string $type, string $key): string
    {
        return Uuid::uuid5(Uuid::NAMESPACE_URL, 'https://vector-logistics.example.test/staging-demo/'.$type.'/'.$key)->toString();
    }
}
