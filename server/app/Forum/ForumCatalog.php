<?php

namespace App\Forum;

use Illuminate\Support\Facades\DB;

final class ForumCatalog
{
    public function initialize(): void
    {
        DB::transaction(function (): void {
            $categories = [
                'announcements' => ['Объявления', 'Announcements', 'Новости команды и обсуждение обновлений.', 'Team news and update discussions.'],
                'transport' => ['Транспорт и маршруты', 'Transport & routes', 'Дороги, станции, железная дорога и порты.', 'Roads, stations, rail and ports.'],
                'industry' => ['Производство и энергия', 'Production & power', 'Мощности, производство, поселение и кадры.', 'Capacity, production, settlements and staffing.'],
                'contracts' => ['Контракты и соперник', 'Contracts & rivals', 'Экономика, стратегии и контракты.', 'Economy, strategies and contracts.'],
                'help' => ['Помощь и ошибки', 'Help & bug reports', 'Вопросы, отчёты и решения.', 'Questions, bug reports and solutions.'],
                'ideas' => ['Идеи и опросы', 'Ideas & polls', 'Предложения и опросы сообщества.', 'Suggestions and community polls.'],
                'general' => ['Общее', 'General', 'Знакомства и обмен опытом.', 'Introductions and shared experiences.'],
            ];
            $position = 0;
            foreach ($categories as $key => [$ru, $en, $descriptionRu, $descriptionEn]) {
                DB::table('forum_categories')->insertOrIgnore([
                    'key' => $key, 'ru' => $ru, 'en' => $en, 'description_ru' => $descriptionRu, 'description_en' => $descriptionEn,
                    'position' => ++$position, 'staff_topics' => $key === 'announcements', 'polls' => $key !== 'announcements',
                ]);
            }
            foreach ([
                'rail' => ['Железная дорога', 'Rail'], 'roads' => ['Дороги', 'Roads'], 'ports' => ['Порты', 'Ports'],
                'cargo' => ['Грузы', 'Cargo'], 'industry' => ['Производство', 'Industry'], 'power' => ['Энергия', 'Power'],
                'settlement' => ['Поселение', 'Settlement'], 'contracts' => ['Контракты', 'Contracts'],
                'rival' => ['Соперник', 'Rival'], 'guides' => ['Гайды', 'Guides'], 'bug' => ['Ошибки', 'Bugs'], 'ideas' => ['Идеи', 'Ideas'],
            ] as $key => [$ru, $en]) {
                DB::table('forum_tags')->insertOrIgnore(compact('key', 'ru', 'en'));
            }
            $position = 0;
            foreach ([
                'helpful' => ['Полезно','Helpful','💡',2], 'solution' => ['Решение','Solution','✅',3],
                'thanks' => ['Спасибо','Thanks','🙌',1], 'agree' => ['Согласен','Agree','👍',1],
                'great_idea' => ['Отличная идея','Great idea','⭐',1], 'good_layout' => ['Хорошая схема','Good layout','🗺',1],
                'interesting' => ['Интересно','Interesting','👀',0], 'surprised' => ['Удивлён','Surprised','😮',0],
                'funny' => ['Весело','Funny','😄',0], 'thinking' => ['Подумаю','Thinking','🤔',0],
                'question' => ['Есть вопрос','Question','❔',0], 'needs_check' => ['Требует проверки','Needs checking','🔍',0],
                'disagree' => ['Не согласен','Disagree','👎',0], 'good_report' => ['Хороший отчёт','Good report','📋',0],
                'reproduced' => ['Повторилось','Reproduced','🔁',0], 'example' => ['Нужен пример','Example needed','📎',0],
                'working_on_it' => ['Беру в работу','Working on it','🛠',0], 'details' => ['Хочу подробнее','More details','📖',0],
            ] as $key => [$ru, $en, $icon, $weight]) {
                $inserted = DB::table('forum_reaction_types')->insertOrIgnore(compact('key', 'ru', 'en', 'icon', 'weight') + ['position' => ++$position]);
                if ($inserted) {
                    DB::table('forum_category_reactions')->insert(array_map(
                        fn ($category) => ['category' => $category, 'reaction' => $key], array_keys($categories)
                    ));
                }
            }
            foreach ([
                'dispatcher' => ['Диспетчер', 'Dispatcher', 'Помощь с организацией перевозок.', 'Helps organise freight.'],
                'route_master' => ['Мастер маршрутов', 'Route master', 'Понятные и проверенные схемы.', 'Shares clear, proven routes.'],
                'guide_author' => ['Автор справочника', 'Guide author', 'Материалы для справочника.', 'Contributes reference material.'],
                'community_helper' => ['Помощник сообщества', 'Community helper', 'Поддержка других участников.', 'Supports fellow players.'],
            ] as $key => [$ru, $en, $descriptionRu, $descriptionEn]) {
                DB::table('forum_title_types')->insertOrIgnore(compact('key', 'ru', 'en') + [
                    'description_ru' => $descriptionRu, 'description_en' => $descriptionEn,
                ]);
            }
            DB::table('forum_rules_versions')->insertOrIgnore([
                'id' => 1,
                'ru' => 'Выбирайте подходящий раздел и объясняйте контекст. Уважайте участников. Удаляйте личные данные, пароли и токены из отчётов. Запрещены спам, накрутка, травля и выдача себя за команду.',
                'en' => 'Choose the right section and explain the context. Respect other members. Remove personal data, passwords and tokens from reports. Spam, manipulation, harassment and impersonating staff are prohibited.',
            ]);
        });
    }
}
