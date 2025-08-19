// Copyright 2016-2024 SICK AG. All rights reserved.
#pragma once

#include "BasicTypes.h"
#include "IInterfaceInfo.h"
#include "TransportLayer.h"
#include "TypedInfoAccessor.h"

#include <GenTL/GenTL.h>

#include <memory>

namespace gentlcpp {

class InterfaceInfo : public IInterfaceInfo
{
public:
  ~InterfaceInfo() noexcept override;

  InterfaceId getId() const override;
  std::string getDisplayName() const override;
  std::string getTransportLayerType() const override;

  template<typename T>
  T getInfo(GenTL::INTERFACE_INFO_CMD_LIST command) const
  {
    return mInfo.getInfo<T>(command);
  }

  template<typename T>
  T getInfo(uint32_t customCommand) const
  {
    return getInfo<T>(
      static_cast<GenTL::INTERFACE_INFO_CMD_LIST>(customCommand));
  }

private:
  friend class TransportLayer;
  InterfaceInfo(std::shared_ptr<const CApi> cApi,
                std::shared_ptr<TransportLayer> transportLayer,
                InterfaceId interfaceId);

private:
  std::shared_ptr<const CApi> mCApi;
  std::shared_ptr<TransportLayer> mParent;
  InterfaceId mInterfaceId;
  TypedInfoAccessor mInfo;
};

}
