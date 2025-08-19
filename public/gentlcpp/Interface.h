// Copyright 2016-2024 SICK AG. All rights reserved.
#pragma once

#include "IInterface.h"
#include "TypedInfoAccessor.h"

namespace gentlcpp {

class ITransportLayer;

#ifdef SWIG
class Interface : public IInterface
#else
class Interface : public std::enable_shared_from_this<Interface>,
                  public IInterface
#endif
{
public:
  Interface(const Interface&) = delete;
  ~Interface() noexcept override;

  GenTL::IF_HANDLE getHandle() override;
  std::shared_ptr<ITransportLayer> getParent() const override;

  std::shared_ptr<IEvent> registerEvent(GenTL::EVENT_TYPE_LIST eventType)
    override;

  bool updateDeviceList(std::chrono::milliseconds timeout) override;
  std::vector<std::shared_ptr<IDeviceInfo>> getDevices() override;

  std::shared_ptr<IDevice> openDevice(
    const DeviceId& deviceId, GenTL::DEVICE_ACCESS_FLAGS_LIST accessFlags)
    override;

  InterfaceId getId() const override;
  std::string getDisplayName() const override;
  std::string getTransportLayerType() const override;
  std::shared_ptr<Port> getPort() override;

  // General get info methods (for the interface)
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

#ifdef SWIG
    EXPLODE_TEMPLATE_TYPES(getInfo);
#endif

private:
  friend class TransportLayer;

  Interface(std::shared_ptr<const CApi> cApi,
            std::shared_ptr<ITransportLayer> transportLayer,
            const InterfaceId& interfaceId);

  uint32_t getDeviceCount();
  DeviceId getDeviceId(uint32_t index);

private:
  std::shared_ptr<const CApi> mCApi;
  // Hold a reference to parent to make sure objects are destructed in correct
  // order
  std::shared_ptr<ITransportLayer> mParent;
  GenTL::IF_HANDLE mHandle;
  TypedInfoAccessor mInfo;
};

}
