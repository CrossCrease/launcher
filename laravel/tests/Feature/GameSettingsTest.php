<?php

use App\Livewire\GameSettingsDialog;
use App\Support\GameSettings;
use App\Support\Library;
use Illuminate\Support\Facades\File;
use Livewire\Livewire;

// A game profile like NHL 17's and an empty launcher data folder, both temporary.
beforeEach(function () {
    $this->root = sys_get_temp_dir().DIRECTORY_SEPARATOR.'cc-settings-'.bin2hex(random_bytes(4));
    File::ensureDirectoryExists($this->root.'/profiles');
    File::ensureDirectoryExists($this->root.'/data/games/testgame/packages/runtime/0.4.6');
    file_put_contents($this->root.'/data/games/testgame/packages/installed.json', json_encode(['runtime' => ['version' => '0.4.6']]));
    file_put_contents($this->root.'/profiles/testgame.json', json_encode([
        'id' => 'testgame', 'name' => 'Test Game', 'packages' => ['runtime'],
        'toggles' => [['id' => 'use_update', 'label' => 'Start with the game update', 'default' => false, 'revision' => 1, 'requires' => 'game_update']],
        'choices' => [
            ['id' => 'resolution', 'label' => 'Render resolution', 'default' => '900p', 'options' => [
                ['value' => '720p', 'label' => '720p (1280x720)', 'minimum_versions' => ['runtime' => '0.4.11']],
                ['value' => '900p', 'label' => '900p (1600x900, original)'],
                ['value' => '1080p', 'label' => '1080p (1920x1080)'],
            ]],
        ],
        'settings' => [
            ['id' => 'online_id', 'label' => 'Online ID', 'pattern' => '^[a-zA-Z0-9_-]{3,16}$', 'on_change' => ['title' => 'Change your online ID', 'skip_label' => 'Just switch to {value}', 'action_label' => 'Rename {previous} to {value}']],
            ['id' => 'password', 'label' => 'Password', 'secret' => true],
            ['id' => 'server_address', 'label' => 'Server', 'pattern' => '^[a-zA-Z0-9.:-]{1,253}$', 'default' => 'default'],
        ],
    ]));
    config(['crosscrease.profiles' => $this->root.'/profiles', 'crosscrease.data_dir' => $this->root.'/data', 'crosscrease.launcher' => '']);
    $this->file = $this->root.'/data/games/testgame/settings.json';
    Library::forget();
});

afterEach(function () {
    File::deleteDirectory($this->root);
    Library::forget();
});

it('writes the launcher\'s own keys and keeps the rest of the file', function () {
    file_put_contents($this->file, json_encode(['password' => 'dpapi:AAAA', 'Choice:Resolution' => '1080p']));
    $s = GameSettings::for('testgame');

    expect($s->choices()[0]['value'])->toBe('1080p'); // keys are compared ignoring case, as in CrossCrease.exe
    expect($s->setChoice('resolution', '900p'))->toBeNull();
    $s->setToggle('use_update', true);

    expect(json_decode(file_get_contents($this->file), true))->toBe([
        'password' => 'dpapi:AAAA',
        'choice:resolution' => '900p',
        'toggle:use_update' => 'true',
        'toggle:use_update:revision' => '1',
    ]);
});

it('refuses an option the installed runtime does not understand', function () {
    $s = GameSettings::for('testgame');
    expect($s->setChoice('resolution', '720p'))->toContain('0.4.11');
    expect(is_file($this->file))->toBeFalse();
});

it('reads a toggle saved for an older revision as its default', function () {
    file_put_contents($this->file, json_encode(['toggle:use_update' => 'true']));
    expect(GameSettings::for('testgame')->toggles(null)[0])->toMatchArray(['on' => false, 'available' => false]);
});

it('checks player settings against the profile and never shows a secret', function () {
    file_put_contents($this->file, json_encode(['password' => 'dpapi:AAAA']));
    $s = GameSettings::for('testgame');
    expect($s->savePlayer(['online_id' => 'x"y']))->toHaveKey('online_id');
    expect($s->savePlayer(['online_id' => 'Skater_9', 'password' => 'leaked']))->toBe([]);
    $saved = json_decode(file_get_contents($this->file), true);
    expect($saved)->toMatchArray(['online_id' => 'Skater_9', 'password' => 'dpapi:AAAA']);
    expect(collect($s->playerSettings())->firstWhere('id', 'password'))->toMatchArray(['set' => true, 'value' => '']);
});

it('asks before changing an online ID that is already set', function () {
    file_put_contents($this->file, json_encode(['online_id' => 'Skater_9']));
    Livewire::test(GameSettingsDialog::class)
        ->call('open', 'testgame', 'player')
        ->assertSee('Online ID')
        ->set('typed.online_id', 'Goalie_1')
        ->call('savePlayer')
        ->assertSet('confirming', ['online_id', 'Skater_9', 'Goalie_1'])
        ->assertSee('Just switch to Goalie_1')
        ->call('savePlayer', true)
        ->assertSet('confirming', null);
    expect(json_decode(file_get_contents($this->file), true)['online_id'])->toBe('Goalie_1');
});

it('opens on the page that needs attention', function () {
    Livewire::test(GameSettingsDialog::class)
        ->call('open', 'testgame')
        ->assertSet('page', 'files'); // the game is not found on this PC
    Livewire::test(GameSettingsDialog::class)->call('open', '../evil')->assertSet('game', '');
});

it('reads the game update version from param.sfo', function () {
    $dir = $this->root.'/CUSA1-UPDATE/sce_sys';
    File::ensureDirectoryExists($dir);
    // One entry, APP_VER = "01.08" (utf-8, format 0x0204).
    $key = "APP_VER\0";
    $value = "01.08\0\0\0";
    $header = "\0PSF".pack('V', 0x101).pack('V', 20 + 16).pack('V', 20 + 16 + 8).pack('V', 1);
    $entry = pack('vvVVV', 0, 0x0204, 6, 8, 0);
    file_put_contents($dir.'/param.sfo', $header.$entry.$key.$value);
    expect(GameSettings::gameUpdateVersion($this->root.'/CUSA1'))->toBe('01.08');
});
