// Copyright 2020-2024 SICK AG. All rights reserved.
#pragma once

#include <gentlcpp/BasicTypes.h>

#include <chrono>
#include <memory>
#include <vector>

namespace gentlcpp {
class IInterfaceInfo;
class IInterface;
class ITransportLayer;
}

namespace genistream {
class IAnyParameters;

/**
 * A cache of open network interfaces and associated interface node maps for a
 * transport layer instance.
 *
 * This is useful to keep the interfaces open and to prevent errors from GenTL
 * by avoiding to open the same network interface more than once.
 *
 * \lowlevel
 */
class ICachedInterfaces
{
public:
  virtual ~ICachedInterfaces() = default;

  /** \return information on all available network interfaces */
  virtual std::vector<std::shared_ptr<const gentlcpp::IInterfaceInfo>>
  getInterfaces(std::chrono::milliseconds timeout) = 0;

  /**
   * Opens a network interface unless it is not already opened.
   *
   * \return the open interface
   */
  virtual std::shared_ptr<gentlcpp::IInterface>
  ensureOpen(const gentlcpp::InterfaceId& id) = 0;

  /**
   * Provides network interface parameters. Opens the interface if not already
   * opened.
   *
   * \return the interface parameters
   * \lowlevel
   */
  AVOID virtual std::shared_ptr<IAnyParameters>
  getParameters(const gentlcpp::InterfaceId& id) = 0;

  /**
   * \return the underlying \ref gentlcpp::ITransportLayer
   * \lowlevel
   */
  AVOID virtual std::shared_ptr<gentlcpp::ITransportLayer>
  getTransportLayer() = 0;
};

}
