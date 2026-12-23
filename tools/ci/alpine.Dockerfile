# The image of the Alpine (musl) jobs of .github/workflows/ci.yml: the SDK of .NET 10, which builds the library and runs the tests of both
# target frameworks as it does on the other systems, with the runtime of .NET 8 added to it from the official runtime image, so that the
# tests of net8.0 run on .NET 8 (an image of the SDK of .NET 10 alone has no runtime of .NET 8, and the runtime of .NET 10 would run them only if it
# were told to roll forward, which tests nothing of .NET 8). Only the files of the runtime are taken; the host and the SDK are those of .NET 10, as on
# the runners of the other systems, where setup-dotnet installs the runtime of .NET 8 next to the SDK that global.json names.
#
# Both images are pinned by the digest of the manifest list of their tag, which covers linux/amd64 and linux/arm64: each runner takes the image of its
# own architecture, and a tag that is not pinned would move under the job. To move to newer images, read the digest of each tag
#     docker buildx imagetools inspect mcr.microsoft.com/dotnet/sdk:10.0-alpine
#     docker buildx imagetools inspect mcr.microsoft.com/dotnet/runtime:8.0-alpine
# (or take Docker-Content-Digest from a HEAD request for the manifest of the tag at mcr.microsoft.com), change the two lines below, and read the
# versions in the log of the next run (the line GATE of the measurements names the runtime that the tests ran on).
#
# Built with:  docker build -t hattat-musl -f tools/ci/alpine.Dockerfile tools/ci
FROM mcr.microsoft.com/dotnet/runtime:8.0-alpine@sha256:a088dd404d4b1c7f7cad246d665eccfd5c05780a99a237a8643063d72dca2b0f AS runtime8
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine@sha256:0294f285d062afacc8b5f6d7febb0cd4ee879320e5585fa15f2f4ebf1feb9ba7
COPY --from=runtime8 /usr/share/dotnet/shared/Microsoft.NETCore.App /usr/share/dotnet/shared/Microsoft.NETCore.App
