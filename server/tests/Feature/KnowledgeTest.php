<?php

namespace Tests\Feature;

use App\Assistant\Sources;
use App\Content\Catalogue;
use App\Content\Editorial;
use App\Models\User;
use Illuminate\Support\Facades\Artisan;
use Illuminate\Support\Facades\DB;
use Tests\TestCase;

final class KnowledgeTest extends TestCase
{
    public function test_bilingual_pack_has_documented_anchors_and_retrieval_cases(): void
    {
        $actor = User::create(['name' => 'Review', 'email' => 'review@example.test', 'password' => 'long test passphrase']);
        $actor->forceFill(['role' => 'admin'])->save();
        config(['online.private_root' => storage_path('framework/testing/kb')]);
        $this->assertSame(0, Artisan::call('online:content-samples', ['--draft-for' => $actor->email]));
        foreach (DB::table('content_revisions')->pluck('id') as $id) app(Editorial::class)->act($id, 'publish', $actor->id);

        $cases = json_decode(file_get_contents(database_path('content/assistant-questions.json')), true, flags: JSON_THROW_ON_ERROR);
        $this->assertGreaterThanOrEqual(40, count($cases));
        $covered = 0;
        $matches = 0;
        $results = [];
        foreach ($cases as $case) {
            $found = app(Sources::class)->find($case['question'], $case['locale'], $case['ruleset'], null, null);
            if ($case['key'] !== null) {
                $accepted = [['key' => $case['key'], 'anchor' => $case['anchor']], ...($case['alternatives'] ?? [])];
                foreach ($accepted as $target) {
                    $article = app(Catalogue::class)->get('help', $target['key'], $case['locale'], $case['ruleset'], null);
                    $this->assertNotNull($article, $case['id']);
                    $this->assertContains($target['anchor'], array_column($article['blocks'], 'anchor'), $case['id']);
                }
                $covered++;
                if (array_intersect(array_column($accepted, 'key'), array_column($found, 'key')) !== []) $matches++;
            }
            $results[] = [
                'id' => $case['id'], 'expected' => $case['key'], 'retrieved' => array_column($found, 'key'),
                'editorial' => $case['editorial'],
            ];
        }
        if ($path = getenv('VL_KB_TEST_OUTPUT')) {
            file_put_contents($path, json_encode(['covered' => $covered, 'retrieved' => $matches, 'questions' => $results],
                JSON_THROW_ON_ERROR | JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE));
        }
        $this->assertGreaterThanOrEqual((int) ceil(0.9 * $covered), $matches, "Retrieval: $matches/$covered");
    }
}
