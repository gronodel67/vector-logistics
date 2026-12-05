<?php

use App\Forum\ForumRead;
use Illuminate\Contracts\Console\Kernel;
use Illuminate\Support\Facades\DB;

require __DIR__.'/../vendor/autoload.php';
$app = require __DIR__.'/../bootstrap/app.php';
$app->make(Kernel::class)->bootstrap();

if (! str_ends_with(DB::connection()->getDatabaseName(), '_forum_load')) {
    exit("Use the isolated forum load database.\n");
}
$read = $app->make(ForumRead::class);
$queries = [
    'category' => $read->listing(['section' => 'transport'], null),
    'tracker' => $read->listing([], null, true),
    'search' => $read->search(['q' => 'steelworks']),
];
$plans = [];
foreach ($queries as $name => $query) {
    $query->limit(26);
    $plan = DB::selectOne('EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) '.$query->toSql(), $query->getBindings());
    $plans[$name] = json_decode($plan->{'QUERY PLAN'}, true, flags: JSON_THROW_ON_ERROR)[0];
}
$counts = DB::selectOne(<<<'SQL'
SELECT (SELECT count(*) FROM users) AS accounts,
       (SELECT count(*) FROM forum_topics) AS topics,
       (SELECT count(*) FROM forum_posts) AS posts,
       (SELECT count(*) FROM
           ((SELECT * FROM forum_activity_source EXCEPT SELECT * FROM forum_topic_activity)
           UNION ALL (SELECT * FROM forum_topic_activity EXCEPT SELECT * FROM forum_activity_source)) q) AS activity_mismatches
SQL);
echo json_encode(['counts' => $counts, 'plans' => $plans], JSON_PRETTY_PRINT | JSON_THROW_ON_ERROR)."\n";
