# Mania common

Code and file formats shared by the Mania programs: [Retro Mania](https://github.com/mdoggett76/retro-mania),
[System Mania](https://github.com/mdoggett76/system-mania) and [Theme Mania](https://github.com/mdoggett76/theme-mania).

- [`docs/suite-contract.md`](docs/suite-contract.md) sets out the files the programs share on a PC.
- `src/Mania.Common` is the C# library: the theme catalogue, the suite theme and the register of installed programs.
  It has no interface code and no packages, so any program can use it.
- `src/Mania.Common.Ai` is for the programs that use AI: the clients for each service, the shared AI settings, Ollama, the
  model lists, usage counts and key protection. It also holds the [AI skills](docs/ai-skills.md) the programs share.
- `src/Mania.Common.Ai.Pages` is the AI Skills page those programs show, where users add to the skills. It needs Avalonia,
  in the version the programs use.
- `src/Mania.Common.Updates` is how a program keeps itself up to date from its GitHub releases: the settings for when it
  looks (as it starts, daily, weekly, monthly), the schedule while it runs, and Velopack.
- [`Mania Font`](Mania%20Font/Mania%20Style%20Guide.md) is the lettering for the Mania logos and icons, an original design made for the
  series, with the style guide and the scripts that make both. The programs do not need it to build.

The C# programs take this repository as a git submodule in their `common` folder. After cloning one of them:

```
git submodule update --init
```

To take a newer version of the common code in a program:

```
git -C common fetch
git -C common checkout <commit or tag>
git add common
```

## Build and test

Needs the .NET 10 SDK.

```
dotnet test Mania.Common.slnx
```
