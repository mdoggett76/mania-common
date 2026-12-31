# Mania common

Code and file formats shared by the Mania programs: [Retro Mania](https://github.com/mdoggett76/retro-mania),
[System Mania](https://github.com/mdoggett76/system-mania) and [Theme Mania](https://github.com/mdoggett76/theme-mania).

- [`docs/suite-contract.md`](docs/suite-contract.md) sets out the files the programs share on a PC.
- `src/Mania.Common` is the C# library: the theme catalogue, the suite theme and the register of installed programs.
  It has no interface code and no packages, so any program can use it.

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
