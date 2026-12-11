<?php

use Illuminate\Support\Facades\Http;

beforeEach(function () {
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
});

it('shows every game and the live numbers in the library', function () {
    $this->get('http://127.0.0.1/?game=nhl17')
        ->assertOk()
        ->assertSee('NHL 17')
        ->assertSee('What works')
        ->assertSee('Online Versus')
        ->assertSee('Games played')
        ->assertSee('Coming to CrossCrease'); // planned profiles stay visible
});

it('opens every other page', function (string $path) {
    $this->get('http://127.0.0.1'.$path)->assertOk();
})->with(['/online', '/stats', '/leaderboards', '/settings']);

it('answers this PC only', function () {
    // A website that points its own name at 127.0.0.1 ("DNS rebinding") is refused.
    $this->get('http://evil.example/')->assertForbidden();
    $this->withServerVariables(['REMOTE_ADDR' => '192.168.1.20'])->get('http://127.0.0.1/')->assertForbidden();
});

it('serves covers only for known games', function () {
    $this->get('http://127.0.0.1/media/cover/nhl17')->assertOk();
    $this->get('http://127.0.0.1/media/cover/..%5C..%5Cwindows')->assertNotFound();
    $this->get('http://127.0.0.1/media/brand/.env')->assertNotFound();
});

it('answers only its own window when the desktop app started it', function () {
    config(['crosscrease.app_token' => 'secret-for-this-session']);
    $this->get('http://127.0.0.1/settings')->assertForbidden();
    $this->withHeader('X-CrossCrease-App', 'wrong')->get('http://127.0.0.1/settings')->assertForbidden();
    $this->withHeader('X-CrossCrease-App', 'secret-for-this-session')->get('http://127.0.0.1/settings')->assertOk();
});
