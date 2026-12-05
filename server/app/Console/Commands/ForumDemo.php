<?php

namespace App\Console\Commands;

use App\Forum\ForumCatalog;
use App\Forum\ForumChanges;
use App\Forum\ForumPolls;
use App\Models\User;
use Illuminate\Console\Command;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;

final class ForumDemo extends Command
{
    protected $signature = 'forum:demo';
    protected $description = 'Подготовить демонстрационные данные в отдельной локальной базе форума';

    public function handle(ForumCatalog $catalog, ForumChanges $changes, ForumPolls $polls): int
    {
        $database = DB::connection()->getDatabaseName();
        $password = getenv('VL_FORUM_DEMO_PASSWORD');
        $secret = getenv('VL_FORUM_DEMO_TOTP');
        if (! app()->environment('local') || ! str_ends_with($database, '_forum_browser') ||
            ! is_string($password) || strlen($password) < 12 || ! is_string($secret) ||
            ! preg_match('/^[A-Z2-7]{16,64}$/D', $secret) || ! config('online.features.forum_write')) {
            $this->error('Нужны локальная база *_forum_browser, флаг записи и демонстрационные параметры среды.');
            return self::FAILURE;
        }
        $catalog->initialize();
        DB::transaction(function () use ($password, $secret, $changes, $polls): void {
            $people = [
                'dispatcher_demo' => ['Диспетчер', 'player'],
                'engineer_demo' => ['Инженер', 'player'],
                'driver_demo' => ['Машинист', 'player'],
                'moderator_demo' => ['Модератор', 'admin'],
                'reviewer_demo' => ['Рецензент', 'moderator'],
            ];
            $users = [];
            foreach ($people as $handle => [$name, $role]) {
                $email = $handle.'@forum.example.test';
                $existing = User::where('email', $email)->first();
                if ($existing) {
                    $users[] = $existing;
                    continue;
                }
                $user = User::create(['name' => $name, 'email' => $email, 'password' => $password]);
                $user->forceFill(['role' => $role,'email_verified_at' => now(),'totp_secret' => $role !== 'player' ? $secret : null])->save();
                $user->refresh();
                if ($role !== 'player') {
                    DB::table('forum_staff_grants')->insertOrIgnore(['user_id' => $user->id, 'category' => $role === 'admin' ? null : 'ideas']);
                }
                $changes->saveProfile($user, ['handle' => $handle, 'display_name' => $name]);
                DB::table('forum_rules_acceptances')->insert(['user_id' => $user->id,'version' => DB::table('forum_rules_versions')->max('id')]);
                $users[] = $user;
            }
            [$author, $engineer, $driver, $admin] = $users;
            if (DB::table('forum_topics')->where('user_id', $author->id)->exists()) {
                return;
            }
            foreach ([
                ['announcements','Добро пожаловать на форум','Обсудите свои маршруты и поделитесь полезными находками.','ru',[],$admin],
                ['transport','Двухпутная линия к грузовому порту','Как вы развели потоки на подходе к станции?','ru',['rail','ports'],$author],
                ['industry','A steady supply for the steelworks','How do you keep enough coal and power during the first contract?','en',['industry','power'],$engineer],
                ['contracts','Первые контракты на поставку руды','Поделитесь рабочим порядком действий в начале партии.','ru',['contracts'],$driver],
                ['help','Разъезд занят после выгрузки','## Наблюдение\n\nСостав ждёт освобождения пути. Как настроить стоянку?','ru',['rail','bug'],$author],
                ['general','Your first logistics map','Share what made your first map easier to read.','en',['guides'],$author],
            ] as [$category, $title, $body, $language, $tags, $owner]) {
                $created = $changes->create($owner, compact('category','title','body','language','tags') + ['kind' => 'topic','operation' => (string) Str::uuid()]);
                if ($category === 'transport') {
                    $reply = $changes->reply($engineer, $created['topic_id'], ['body' => 'Оставьте отдельный путь для обратного рейса.', 'reply_to' => $created['post_id'], 'operation' => (string) Str::uuid()]);
                    $changes->reply($driver, $created['topic_id'], ['body' => 'Проверил схему на двух составах. Очередь стала короче.', 'reply_to' => $reply['post_id'], 'operation' => (string) Str::uuid()]);
                }
            }
            $template = ['category' => 'ideas','kind' => 'poll','language' => 'ru','tags' => ['ideas'],
                'options' => ['Железнодорожный узел','Грузовой порт','Промышленная ветка'],'duration' => 14];
            $open = $changes->create($author, $template + ['title' => 'Какой маршрут разобрать следующим?', 'body' => "## Разбор маршрутов\n\nВыбираем тему следующего разбора сообщества.",
                'question' => 'Какой маршрут вы хотите увидеть?', 'operation' => (string) Str::uuid()]);
            $polls->ownerChange($author, $open['topic_id'], 'submit', ['expected_revision' => 1,'operation' => (string) Str::uuid()]);
            $polls->decision($admin, $open['topic_id'], ['expected_revision' => 2,'decision' => 'approve','operation' => (string) Str::uuid()]);
            $choice = DB::table('forum_poll_options')->where('poll_id', $open['topic_id'])->orderBy('position')->value('id');
            $polls->vote($engineer, $open['topic_id'], $choice);
            $polls->vote($driver, $open['topic_id'], $choice);
            $changes->reply($engineer, $open['topic_id'], ['body' => 'Для железнодорожного узла добавьте пример с разъездом.', 'reply_to' => $open['post_id'], 'operation' => (string) Str::uuid()]);
            $pending = $changes->create($driver, $template + ['title' => 'Выбираем тему для нового справочника', 'body' => 'Предлагаю собрать примеры из обсуждений форума.',
                'question' => 'Какую тему разобрать первой?', 'operation' => (string) Str::uuid()]);
            $polls->ownerChange($driver, $pending['topic_id'], 'submit', ['expected_revision' => 1,'operation' => (string) Str::uuid()]);
        });
        $this->info('Демонстрационные обсуждения готовы.');
        return self::SUCCESS;
    }
}
