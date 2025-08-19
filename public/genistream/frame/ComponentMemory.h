// Copyright 2021-2024 SICK AG. All rights reserved.
#pragma once

#include "genistream/Avoid.h"

#include <cstdint>
#include <functional>

namespace genistream { namespace frame {

/**
 * Class representing a memory are to store \ref Component memory.
 *
 * It can be created to be referring to data or allocate and keep ownership of
 * data memory, i.e., be responsible for deleting the data pointed to.
 */
class ComponentMemory
{
public:
  /**
   * Creates a ComponentMemory object referring to memory, i.e., not taking
   * ownership of it.
   */
  static ComponentMemory refer(uint8_t* data);

  /**
   * Creates a ComponentMemory object that allocates memory and keeps ownership,
   * i.e., it will ensure the memory is deleted when the last object is
   * destroyed.
   *
   * \param size number of bytes to allocate
   */
  static ComponentMemory allocate(size_t size);

  /**
   * Creates a DataPointer object that takes ownership of the data, i.e., it
   * will ensure the data is deleted when the last object is destroyed.
   *
   * \note The data must be allocated as an array of `uint8_t` since it will be
   *       deleted as such.
   * \deprecated Prefer using \ref allocate().
   */
  AVOID static ComponentMemory takeOwnership(uint8_t* data);

  ComponentMemory(ComponentMemory&& other) noexcept;
  ~ComponentMemory();

  ComponentMemory(const ComponentMemory&) = delete;
  ComponentMemory& operator=(const ComponentMemory&) = delete;
  ComponentMemory&& operator=(ComponentMemory&&) = delete;

  /** \return a pointer to the memory */
  operator uint8_t*() const;
  /** \return a pointer to the memory */
  uint8_t* get() const;

private:
  ComponentMemory() = default;

private:
  uint8_t* mData = nullptr;
  std::function<void(uint8_t*)> mRelease = [](uint8_t*) {};
};

}}
