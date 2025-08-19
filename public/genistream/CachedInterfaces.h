// Copyright 2019-2024 SICK AG. All rights reserved.
#pragma once

#include "Avoid.h"
#include "ICachedInterfaces.h"

#include <gentlcpp/BasicTypes.h>

#include <chrono>
#include <map>
#include <memory>
#include <vector>

namespace gentlcpp {
class InterfaceInfo;
class Interface;
class ITransportLayer;
}

namespace genistream {
class NodeMapPortPair;

/**
 * Implementation of \ref ICachedInterfaces using GenTL.
 *
 * \lowlevel
 */
class CachedInterfaces : public ICachedInterfaces
{
public:
  /**
   * You should normally not have to use this constructor. Instead use \ref
   * CameraDiscovery. If you want to write a camera discovery implementation
   * optimized for your use case it might still be relevant to use this class.
   *
   * \lowlevel
   */
  AVOID explicit CachedInterfaces(
    std::shared_ptr<gentlcpp::ITransportLayer> transportLayer);

  std::vector<std::shared_ptr<const gentlcpp::IInterfaceInfo>>
  getInterfaces(std::chrono::milliseconds timeout) override;

  std::shared_ptr<gentlcpp::IInterface>
  ensureOpen(const gentlcpp::InterfaceId& id) override;

  std::shared_ptr<IAnyParameters>
  getParameters(const gentlcpp::InterfaceId& id) override;

  AVOID std::shared_ptr<gentlcpp::ITransportLayer> getTransportLayer() override;

private:
  CachedInterfaces(const CachedInterfaces&) = delete;
  CachedInterfaces& operator=(const CachedInterfaces&) = delete;

private:
  std::shared_ptr<gentlcpp::ITransportLayer> mTransportLayer;

  /**
   * A cache of opened interfaces and associated node map port pairs. Uses
   * shared_ptr so that this cache prevents the interfaces from closing when no
   * longer used.
   */
  std::map<gentlcpp::InterfaceId, std::shared_ptr<gentlcpp::IInterface>>
    mOpenInterfaces;

  /** A cache of loaded interface parameters. */
  std::map<gentlcpp::InterfaceId, std::shared_ptr<NodeMapPortPair>>
    mInterfaceParameters;

  // Allow implementation of interface functions marked as deprecated
#pragma warning(suppress : 4996)
};

}
