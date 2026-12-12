# Blog Tests

Unit, bUnit, and Playwright end-to-end tests for the blog.

## Setup for testing

### Build the test project

```sh
dotnet build test/Blog.Tests/Blog.Tests.csproj
```

### Install Playwright browsers

Run the `playwright.ps1` script generated in the build output directory:

```powershell
./test/Blog.Tests/bin/Debug/<tfm>/playwright.ps1 install
```

### Run the tests

```sh
dotnet test -e DOTNET_ENVIRONMENT=CI -s ./test/Blog.Tests/ci.runsettings
```

Omit `-e DOTNET_ENVIRONMENT=CI` to open the HTML coverage report after a local run.