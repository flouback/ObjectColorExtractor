# Spec: ObjectColorExtractor

This the brief to start the project. Later changes and decisions can be recorded in AGENTS.md and README.md; this file keeps the starting point.

## Goal

Build a small .NET MAUI app that runs a small language model on the device with ONNX Runtime,
using an AI assistant (Claude or the tool you would normally use), and share it.

The point is not a polished product. It is to show how the project is set up from scratch and
how a model gets running on a device with an AI assistant at your side.

## Feature

One feature only: the user types a short sentence, and the model extracts two fields from it,
**object** and **color**.

| Sentence | object | color |
|---|---|---|
| "I want a blue square" | square | blue |
| "I want a brown car" | car | brown |
| "I want a car" | car | *(empty)* |

If a field isn't in the sentence, leave it **empty** rather than guess.

## Hard constraints

- .NET MAUI.
- On-device inference with ONNX Runtime (for example ONNX Runtime GenAI) and a small language
  model of your choice.
- No cloud LLM calls for the extraction.

## Plus points

- The README explains the next steps for using a different runtime and where it would fit into
  the codebase, making it easy to switch between runtimes.

## Repository rules

- Don't commit model weights.
- The README explains how to get the model.
