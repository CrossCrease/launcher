<?php

namespace Tests\Feature;

use Illuminate\Support\Facades\Http;
use Tests\TestCase;

class ExampleTest extends TestCase
{
    protected function setUp(): void
    {
        parent::setUp();
        // No real requests: the website and the ID service answer with fixed data.
        Http::preventStrayRequests();
        Http::fake([
            '*/assets/games.json' => Http::response(['games' => [
                ['id' => 'nhl17', 'name' => 'NHL 17', 'stateLabel' => 'Playable', 'modes' => [['name' => 'Online Versus', 'status' => 'playable', 'online' => true, 'note' => '']]],
            ]]),
            '*/stats' => Http::response(['servers' => [
                ['game' => 'nhl17', 'online' => true, 'playersOnline' => 3, 'activeGames' => 1, 'gamesPlayed' => 38, 'playersSeen' => 16, 'peakPlayers' => 4, 'totals' => ['gamesReported' => 28, 'goals' => 107], 'history' => ['stepMinutes' => 60, 'end' => '2026-12-11T21:00:00Z', 'peaks' => [0, 1, 2, 3]]],
            ]]),
            '*/matches*' => Http::response(['games' => [['game' => 'nhl17', 'live' => [], 'searching' => []]], 'results' => [], 'total' => 0, 'more' => false]),
            '*/players' => Http::response(['games' => [['game' => 'nhl17', 'players' => [['name' => 'ray_ping', 'games' => 26, 'online' => false]]]]]),
            '*' => Http::response([], 404),
        ]);
        config(['crosscrease.id_file' => __DIR__.'/no-id.json']);
    }

    public function test_the_library_shows_every_game_and_the_live_numbers(): void
    {
        $page = $this->get('http://127.0.0.1/?game=nhl17');
        $page->assertOk();
        $page->assertSee('NHL 17');
        $page->assertSee('What works');
        $page->assertSee('Online Versus');
        $page->assertSee('Games played');
        $page->assertSee('Coming to CrossCrease'); // planned profiles stay visible
    }

    public function test_the_other_pages_open(): void
    {
        foreach (['/online', '/stats', '/leaderboards', '/settings'] as $path) {
            $this->get('http://127.0.0.1'.$path)->assertOk();
        }
    }

    public function test_it_answers_this_pc_only(): void
    {
        // A website that points its own name at 127.0.0.1 ("DNS rebinding") is refused.
        $this->get('http://evil.example/')->assertForbidden();
        $this->withServerVariables(['REMOTE_ADDR' => '192.168.1.20'])->get('http://127.0.0.1/')->assertForbidden();
    }

    public function test_covers_are_served_only_for_known_games(): void
    {
        $this->get('http://127.0.0.1/media/cover/nhl17')->assertOk();
        $this->get('http://127.0.0.1/media/cover/..%5C..%5Cwindows')->assertNotFound();
        $this->get('http://127.0.0.1/media/brand/.env')->assertNotFound();
    }
}
