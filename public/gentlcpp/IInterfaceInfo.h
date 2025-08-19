// Copyright 2016-2024 SICK AG. All rights reserved.
#pragma once

#include "BasicTypes.h"

#include <string>

namespace gentlcpp {

/**
 * Represents information about an interface which can be retrieved without
 * being opening it.
 *
 * \see \ref ITransportLayer::getInterfaces() to get instances
 */
class IInterfaceInfo
{
public:
  virtual ~IInterfaceInfo() noexcept = default;
  virtual InterfaceId getId() const = 0;
  virtual std::string getDisplayName() const = 0;
  virtual std::string getTransportLayerType() const = 0;
};

}
